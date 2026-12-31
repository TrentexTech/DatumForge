# Editing workflow

The ribbon, command bar and viewport share a [drawing command engine](architecture.md#drawing-commands). You can start a tool in the ribbon, click a reference point, then type the next point in the command bar. Completed geometry edits share one undo history per drawing.

See [mechanical drafting](mechanical.md) for projected views and construction guides.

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

With a project active, choose **Project drawing** and enter a unique name, or choose **Standalone drawing** to work independently. Click **Create drawing** or press **Enter**. Project drawings use the project's default units. Standalone drawings start in millimeters. Both start with an empty **Layer 0** and a **Model** layout.

## Saving and closing standalone drawings

An asterisk beside a standalone drawing's name marks unsaved edits. Hover over the name or marker to read the full name and save status. Press **Ctrl+S** to save. On the first save, enter a file name, choose a folder with **Browse** or type its path, then click **Save**. DatumForge adds the `.dfdraw` extension if needed and lists the file in **Recent files**. Subsequent saves update that file directly.

Click **×** on the tab to close it. Unmodified tabs close immediately. For modified drawings, choose **Save**, **Discard**, or **Cancel**. Cancelling **Save As** keeps the drawing open. After an unexpected exit, DatumForge automatically reopens available [recovery copies](user-data.md#temporary-drawings) as unsaved tabs.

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

## Project drawings

Use the drawing tabs above the viewport to switch drawings. Switching clears the current selection and any unfinished point entry. Each drawing keeps its own layers, geometry and undo history. The layout tabs below the viewport belong to the selected drawing. Their **+** adds another view of that drawing. When you switch between open projects, DatumForge remembers the last drawing and layout you used in each.

**Save** from a project drawing writes the whole project, including newly created drawings. Reopening the project restores the drawing tabs in project order. **File → Open drawing** switches to an already open file or opens a separate drawing without adding it to the project.

## Importing a standalone drawing

Select the destination project, choose **File → Import drawing**, and pick a standalone `.dfdraw` file. If the drawing is already open, the copy includes its current edits. Save an untitled drawing first so you can select its file.

The copy opens in a new drawing tab with its original units, layers, and geometry, a fresh **Model** layout, and an empty undo history. If the name is already in use in that project or its open tabs, DatumForge adds a number such as **Detail (2)**.

Press **Ctrl+S** on the imported tab to write the copy to the project's `drawings` folder. Importing and saving the project leave the source file unchanged. Each copy can be edited independently.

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

## Layers

Creating a layer, switching the current layer, changing visibility or locking, and applying layer properties each take one **Undo** step. Undo also restores the previous current layer. A new edit clears **Redo**. A script run with **One undo step** keeps its layer and geometry changes together.

The **Layers** panel shows the current layer at the top and highlights its row in green. Click a layer name to draw on it, or click **+** to add a layer and make it current. If the panel is closed, restore it with **View → Layers**.

- New geometry goes onto the layer that is current when you finish the operation. Changing the current layer leaves existing objects on their original layers.
- To reassign existing objects, select them in the viewport, click **Move to layer** at the bottom of **Layers**, then choose a visible, unlocked layer. The number on the button is the selection count. The objects keep their positions and take on the destination layer’s appearance. The current drawing layer stays the same.
- Locked objects and objects already on the destination layer stay where they are. After a successful move the selection clears. **Undo** restores all moved objects to their original layers in one step.
- Click the pencil on a layer to edit its name, color, line type and line weight. Names must be unique within the drawing. Choose a color swatch or type a six-digit hex value such as `#46D9F0`. Choose a weight preset or enter a positive value in millimeters using a decimal point or comma.
- Check the stroke preview, then click **Apply** to update existing objects on the layer and future objects drawn on it. Editing a layer keeps the current layer and selection unchanged. **Cancel** or **Esc** discards the edits.
- Use the eye to show or hide a layer. Use the padlock to protect its objects from edits. Visible locked layers remain available for object snapping.
- Hiding or locking the current layer makes the first visible, unlocked layer current. If none are available, show and unlock a layer or add one to continue drawing.

Each drawing remembers its current layer and layer properties when saved.

### Deleting a layer

Click the **trash icon** on a layer and review the object count. Unlock a locked layer before deleting it. The last layer in a drawing cannot be deleted.

- If the layer contains objects, choose a visible, unlocked destination to keep them. They retain their geometry and take on the destination layer’s appearance. To remove the objects as well, explicitly select **Delete the objects too**.
- If you delete the current layer, the destination becomes current. Without a destination, the first visible, unlocked layer becomes current if one is available.
- **Cancel** or **Esc** leaves the drawing unchanged. **Undo** restores the layer and its objects in one step.

## Selection

- Click an entity with **Select** to replace the current selection.
- Drag from left to right to select only entities fully enclosed by the blue selection window.
- Drag from right to left to select every entity touched by the green crossing window.
- While dragging, matching entities use the window's blue or green highlight to preview the pending selection.
- In **Select**, the green highlight previews what a click will select. A stroke under the center dot takes priority. If the dot is over empty space, the nearest stroke wins among objects whose paths are within 3 screen pixels. The topmost object wins ties.
- Hold **Ctrl** or **Shift** while clicking to toggle entities in the selection set.
- Selected entities use a cyan highlight. Editable objects show white [grips](#interactive-grips) in Select.
- Hidden-layer entities are not selectable. Locked-layer entities may be selected for inspection but are excluded from editing operations.
- **Escape** clears a pending distance first, then cancels the point operation and keeps its tool. With no operation active, **Escape** returns to Select. In Select it clears the current selection.

### Quick selection

Open the arrow beside **Modify → Select** to change the selection without editing the drawing. For example, pick a single hole and choose **Same type and layer** to select all circles on its layer. Use **Same type** to include circles on other visible layers.

| Menu item | Canvas shortcut | Command |
|---|---|---|
| Select all visible | Ctrl+A | `SELECT ALL` |
| Select all editable | | `SELECT EDITABLE` |
| Select last object | | `SELECT LAST` |
| Select by type | | `SELECT TYPE Circle` |
| Select by layer | | `SELECT LAYER "Outer rims"` |
| Select by view | | `SELECT VIEW "Detail B"` |
| Same type and layer | | `SELECT SIMILAR` |
| Same type | | `SELECT SAME TYPE` |
| Same layer | | `SELECT SAME LAYER` |
| Invert selection | Ctrl+I | `SELECT INVERT` |
| Previous selection | Ctrl+Shift+P | `SELECT PREVIOUS` |
| Clear selection | Ctrl+Shift+A | `SELECT NONE` |

With multiple examples, **Same type and layer** matches each pair separately. **Invert** selects the remaining visible objects. **Select all editable** excludes locked layers. When a Modify tool is collecting targets, these actions only consider objects that the tool accepts.

Use **Previous selection** after clearing a selection or moving a group to pick those objects again. It recalls the last nonempty set of objects, skips missing or hidden objects and resets when you switch drawings. It remembers whole objects, including when you originally picked individual Stretch vertices.

The shortcuts apply while selecting on the canvas. Shortcuts assigned in Settings take priority. In text fields, **Ctrl+A** still selects text. If a script uses a new option word as an object name, the name takes priority in `SELECT name`.

## Interactive grips

Select an object, then hover over a white square. The grip turns gold. Drag it and release to apply the green preview, or click once and pick the destination with a second click. **Esc** or right-click cancels the grip without clearing the selection. If the proposed shape is invalid, choose another point or cancel.

The cyan crosshair shows a gold badge for the grip's action. A line ending in a square marks a point you can reshape, four arrows move the entire object, a square on a corner resizes a rectangle, and a circle with a spoke changes the radius. During placement the badge follows the target, including when it snaps.

| Grip | What changes | Numeric input |
|---|---|---|
| Line endpoint | The opposite endpoint stays fixed | New line length from the fixed endpoint |
| Circle or ellipse center | The entire object moves | Distance to move |
| Elliptical arc endpoint | Slide the endpoint along the ellipse and keep the other end fixed | Distance from the original endpoint |
| Either end of an ellipse axis | The center, angle and other radius stay fixed | New radius for that axis |
| Any of four circle quadrants | The center stays fixed | New radius |
| Rectangle corner | The opposite corner and edge directions stay fixed, including on rotated rectangles | Distance to move the corner |
| Bézier anchor | Move the anchor and its attached handles together | Distance to move the anchor |
| Bézier handle | Adjust one end of a span while keeping the anchors fixed | Distance to move the handle |
| Spline fit point | Move the point and reshape nearby spans. The closing point follows the first grip | Distance to move the point |
| Polyline vertex | The adjoining segments follow the vertex. A closed polyline stays closed | Distance to move the vertex |
| Arc point | The arc passes through its three updated points | Distance to move the point |
| Text insertion point or dimension definition point | The chosen point moves | Distance to move the point |

Aim with the pointer, type a value and press **Enter**. For a length or distance, use **Tab** to enter an angle in degrees. For example, click the right grip of a circle and enter `35` to set its radius to 35 drawing units. To move a point by an exact offset, enter `@10,-5` in the command bar. Relative coordinates start at the grip's original position. Absolute coordinates such as `100,50` also work.

Grid, tracking and object snaps apply during placement. The object being edited is excluded from object snapping. Only the chosen object changes, even with multiple objects selected. **Undo** reverses the whole grip edit in one step. Hold **Ctrl** or **Shift** when clicking to toggle selection instead of starting a grip edit.

## Entity properties

Select geometry to replace the drawing summary in **Properties** with the selection's editable fields. Restore a removed panel from **View → Properties**. Drag its divider to resize it. The header shows the drawing units and either the object number or selection count.

Edit one field at a time. Numeric fields accept the same [expressions](#variables-and-expressions) and variables as the command bar. The green preview and related measurements update as you type. **Enter** or **Apply** commits one undo step. **Esc** in the field or **Cancel** discards it. Editing another field or changing selection discards an unfinished preview. Only applied edits are saved.

Select multiple objects to edit their shared properties. **Mixed** means the values differ. An edit applies to every selected object together. If any object is on a locked or hidden layer or the result would be invalid, nothing changes. The layer picker lists visible, unlocked destinations. Color, line type and line weight come from the layer.

Use `SET property value` on the selection in the command bar, a script or MCP. Hover a field to see its command key. Use drawing units for distances and degrees for angles.

| Selection | Property keys | Effect |
| --- | --- | --- |
| All types | `LAYER` | Move to a layer by name. Quote names containing spaces. |
| Line, aligned dimension | `STARTX`, `STARTY`, `ENDX`, `ENDY`, `LENGTH`, `ANGLE` | Length and angle move the end while keeping the start fixed. Dimensions also support `OFFSET`. |
| Horizontal, vertical or rotated dimension | `STARTX`, `STARTY`, `ENDX`, `ENDY`, `LENGTH`, `OFFSET` | Length moves the second point along the measurement axis. Offset moves the dimension line while keeping both reference points fixed. |
| Radius or diameter dimension | `CENTERX`, `CENTERY`, `LABELX`, `LABELY`, `ANGLE`, and either `RADIUS` or `DIAMETER` | Move the center and label together, reposition the label, rotate the leader or edit the annotation's measurement. |
| Angular dimension | `VERTEXX`, `VERTEXY`, `RADIUS`, `STARTANGLE`, `ANGLE` | Move the vertex and rays together, resize the arc, rotate the annotation or change the counterclockwise sweep in degrees. |
| Elliptical arc | `CENTERX`, `CENTERY`, `RADIUSX`, `RADIUSY`, `ANGLE`, `STARTANGLE`, `SWEEP` | Edit the ellipse and the local start and signed sweep in degrees. |
| Ellipse | `CENTERX`, `CENTERY`, `RADIUSX`, `RADIUSY`, `ANGLE` | The angle sets the direction of the first radius. |
| Circle | `CENTERX`, `CENTERY`, `RADIUS`, `DIAMETER` | Keep the radius grip on the rim. |
| Arc | `CENTERX`, `CENTERY`, `RADIUS`, `STARTANGLE`, `SWEEP` | Positive sweeps go counterclockwise. Use a nonzero sweep of less than 360° in magnitude. |
| Rectangle | `ORIGINX`, `ORIGINY`, `WIDTH`, `HEIGHT`, `ANGLE` | Resize or rotate about the first stored corner, preserving mirrored orientation. |
| Bézier | `V1X`, `V1Y`, `V2X`, `V2Y`, … | V1 and V4 are the first two anchors. V2 and V3 are their control handles. Each additional span adds two handles and one anchor. |
| Polyline or spline | `V1X`, `V1Y`, `V2X`, `V2Y`, … | Use the vertex arrows in the panel. The repeated closing point follows vertex 1. |
| Text | `INSERTIONX`, `INSERTIONY`, `ALIGNMENT`, `HEIGHT`, `ROTATION`, `TEXT` | Use `SET ALIGNMENT Middle Center` to center text around its insertion point. Use `SET TEXT "Front view"` for a multiword label. |

For example, run these lines in a blank drawing. The script commits as a single transaction and leaves the circle selected.

```text
LET pitch = 30
CIRCLE Rim = 0,0 50
SELECT Rim
SET RADIUS pitch * 3
INSPECT Rim
```

## Cursor and live measurements

When selecting objects, aim with the white dot at the center of the crosshair. The gaps around it keep nearby geometry visible. The cursor stays the same size as you zoom. The arms and symbol change without moving the click point.

| Selection cursor | Meaning |
|---|---|
| White | No selectable object under the pointer |
| Mint | The pointer is over an eligible object |
| Cyan with a gold badge | The pointer is over an [editable grip](#interactive-grips) |
| Amber padlock | You can select the object for inspection. Its layer is locked. |
| Mint plus or red minus | With **Ctrl** or **Shift** held, a click adds the object to the selection or removes it |
| Solid blue rectangle | Dragging right selects only objects fully inside the window |
| Dashed green rectangle | Dragging left also selects objects crossed by the window |

When a command asks you to select objects, the cursor follows that command's eligibility rules. **Split**, **Trim**, **Extend** and **Offset** take one target immediately, so they omit the plus and minus symbols.

While drawing, a pale blue symbol beside the crosshair shows the active tool. Line, Polyline, Spline, Bézier, Polygon, Circle, Ellipse, Arc and Rectangle show the shape being drawn. **T** marks text insertion. Dimension symbols show the measurement direction, **R** for radius, **Ø** for diameter or an angle. Three squares distinguish the three-point angle. The symbol follows the target and flips inward near the edge of the drawing area.

A **red circle with a slash** replaces the tool or grip symbol when the current point would be rejected. The crosshair, snap marker and live readout stay visible. For example, a line cannot end where it starts, and **Extend** needs a boundary ahead of the chosen end. Move to a valid point, correct the measurement or make a layer editable to restore the usual symbol.

The crosshair marks the point the next click will use. A small white dot shows the mouse position when it moves away from that point. A dotted line connects them over larger distances. Green indicates free positioning, grid snapping or tracking. Gold identifies an object snap, with its name and symbol at the target. The floating readout shows the target coordinates and moves away from the starting point when space allows. Select and pan use the bottom-right mouse coordinates.

With **Circle**, pick a center or type its coordinates. The center stays marked while you move the pointer. The dashed radius and the displayed value both end at the crosshair. Clicking the center again keeps the operation open so you can choose a nonzero radius.

Lines and polyline segments show length and direction, rectangles show width and height, and three-point arcs show radius and signed sweep once the points define an arc. Move and Copy show the displacement along each axis. Rotate and Scale mark the pivot and show the rotation angle or scale factor. Lengths use the drawing's units. Press **Escape** to abandon the current operation.

## Modify tools

Choose a modify tool before or after selecting the objects. If you have already selected the required objects, the tool starts immediately.

The cursor shows the tool's ribbon symbol while you pick objects. The crosshair turns mint over an eligible object. Selection modifiers and window or crossing drags temporarily replace the symbol with the selection action. For tools that need a placement or cut point, the symbol then follows that point.

With nothing selected, choose a tool on **Modify**, use its shortcut or type its name or alias in the command bar.

- **Move, Copy, Rotate, Scale, Mirror, Array, Join, Explode and Erase** let you build a selection. Click objects to add them, or drag a window or crossing box. Hold **Ctrl** or **Shift** to toggle objects. Press **Enter**, **Space** or right-click on the canvas to confirm. Join, Explode and Erase apply the edit at confirmation. The other tools then ask for the first point.
- **Stretch** lets you select individual vertices or shared endpoints. Drag a box around them or click a vertex, then press **Enter** to choose the displacement.
- **Split, Trim and Extend** need one eligible object. Pick it once to start the preview. Your next click sets the split point, chooses the portion to trim or picks the end to extend.
- **Offset** takes one object. Enter a distance, then click the side for the copy.
- **Fillet** takes one rectangle, one polyline corner or two straight segments. A two-vertex polyline counts as one segment. Enter a radius and pick the corner.
- **Chamfer** takes the same targets as Fillet. Enter one or two distances and pick the corner.
- While picking objects, **Esc** cancels a box in progress. Otherwise it discards the pending selection and returns to Select. Selecting objects creates no undo step.

The selection stage skips hidden, locked and unsupported objects. Use [quick selection](#quick-selection), `SELECT #001` or `SELECT name` to replace the pending selection. For a transform, Join, Explode or Erase, submit an empty line to confirm. Scripts require complete commands with targets selected in advance or specified on the command line.

After selection, object snapping is evaluated before grid snapping for pointer input. Grid and polar steps, `ROUND()`, coordinate readouts and dimension labels round halfway values to the nearest even result. For example, 2.5 steps becomes 2 and 3.5 becomes 4. Labels round the shortest decimal representation of the measurement, so 2.675 at two places reads 2.68. Presentation rounding leaves the geometry unchanged.

- **Move** shows the original in dimmed blue and the [new position](#move-and-copy) in green.
- **Copy** keeps the original bright blue and shows the [proposed copy](#move-and-copy) in green. Copies retain geometry and layer ownership but receive new entity IDs.
- **Rotate** uses the center of the editable selection. Click the arrow beside it for [Rotate around point](#rotate-around-point).
- **Scale** uses the center of the editable selection. Click a reference point away from the center, then move the pointer to preview the new size. Click to apply or press **Esc** to cancel. To hold a different point fixed, click the arrow beside **Scale** and choose [Scale around point](#scale-around-point).
- **Mirror** shows a live reflection across a [two-point axis](#mirror). Click once to start the axis and again to apply the reflection.
- **Stretch** [moves selected vertices together](#stretch) while the other vertices stay fixed.
- **Array** [repeats the selection along a line, in a grid or around a center](#array).
- **Split** divides [one selected object](#split) into two pieces.
- **Trim** removes [the picked portion](#trim) up to the nearest intersections.
- **Extend** lengthens [one end of an open path](#extend) to the next boundary.
- **Offset** creates a [parallel or concentric copy](#offset) on the same layer.
- **Fillet** [rounds a corner with a tangent arc](#fillet).
- **Chamfer** [cuts a straight bevel across a corner](#chamfer).
- **Join** [combines connected paths into a polyline, arc or circle](#join-and-explode).
- **Explode** [separates paths into lines and circles into arcs](#join-and-explode).
- **Erase** removes the selection immediately if you select first. **Delete** also erases an existing selection.

Degenerate operations, such as a zero-distance move or a rotation reference at the pivot, do not create journal entries.

Before the first click, the viewport marks the resolved insertion or reference point beneath the pointer and extends horizontal and vertical alignment guides across the viewport. After that point is set, a dimmer guide pair stays anchored to the first point while a brighter pair follows the moving preview point. Line-like tools and most transforms show a reference-to-target guide. Rotate and Scale show both the reference and the target from the pivot, rectangles show their pending bounds, and circles show their pending radius. Both preview stages use the same object-snap, grid-snap, and orthographic result that the next click will commit.

### Move and Copy

1. Select one or more objects and choose **Modify → Move** or **Modify → Copy**.
2. Click a base point. A gold bullseye marks it. To place a particular corner precisely, snap to that corner.
3. Move the pointer to preview the destination in green. The gold arrow runs from the base point toward the target. **ΔX** and **ΔY** show how far the objects will shift horizontally and vertically.
4. Click to apply, or aim in the desired direction, type a distance and press **Enter**. Use **Tab** to enter an exact angle.

Press **Esc** to cancel the preview. If you have typed a measurement, the first **Esc** clears it. One **Undo** restores the moved objects or removes the new copies.

### Rotate around point

1. Select one or more objects. On **Modify**, click the arrow beside **Rotate** and choose **Rotate around point**.
2. Click the point that should stay fixed. You can snap to a corner, use geometry on another object, or pick an empty spot. A gold bullseye marks this pivot.
3. Click a different point to set the starting direction. To turn a rectangle around its bottom-left corner, use that corner as the pivot and the bottom-right corner as the reference.
4. Move the pointer directly above the pivot to preview a 90° counterclockwise turn. The dashed gold line shows the starting direction, the green line follows the target, and the curved arrow shows the turn. The original stays dimmed in blue while the green outline previews the result.
5. Click to apply, or type a signed angle in degrees and press **Enter**. Negative angles turn clockwise.

Press **Esc** to pick a new pivot. If you have typed an angle, the first **Esc** clears it. One **Undo** reverses the whole rotation. The main **Rotate** button always uses the selection center and starts at step 3.

### Scale around point

1. Select one or more objects. On **Modify**, click the arrow beside **Scale** and choose **Scale around point**.
2. Click the point that should stay fixed. You can snap to a corner or another object's endpoint, or click in empty space. A gold bullseye marks this pivot.
3. Click a different point to set the reference distance. For example, to keep a rectangle's bottom-left corner fixed, pick it as the pivot and use the bottom-right corner as the reference.
4. Move the pointer to preview the result in green over the dimmed blue original. The gold arrow shows where the reference point moves. Only distance from the pivot matters. Move halfway back to the pivot for **0.5×** or twice as far away for **2×**.
5. Click to apply, or type a positive factor such as `0.5` or `2` and press **Enter**.

Press **Esc** to pick a new pivot. If you have typed a factor, the first **Esc** clears it. One **Undo** restores the whole selection. The main **Scale** button always uses the selection center.

### Mirror

1. Select one or more objects and choose **Modify → Mirror**.
2. Click the first point on the reflection axis. A gold bullseye marks this fixed point.
3. Move the pointer to aim the axis. The solid gold line joins the two points and the dashed ends show how the axis extends across the drawing. The readout shows the distance and angle between the points.
4. Check the green reflection against the dimmed blue original. A gold arrow shows where the selection center moves. For a left-to-right flip, aim straight up or down from the first point.
5. Click the second point to apply the reflection. The selected objects move to the green positions. Circles keep their radius. Press **Esc** before the second click to cancel the preview or **Undo** after it to restore the original.

### Stretch

1. Choose **Modify → Stretch** or enter `STRETCH` (`S` or `STR`).
2. Drag a box in either direction around the vertices to move. A line passing through the box with both ends outside stays fixed. Click a shared endpoint to select all editable vertices at that location. Click an edge away from its vertices to select the whole object.
3. Check the square markers. Add more vertices or hold **Ctrl** or **Shift** to toggle them. Press **Enter**, **Space** or right-click to confirm.
4. Pick a base point. Move the pointer to preview the stretch in green, then click the target or type a displacement such as `@20,0`. One **Undo** restores all affected objects.

You can also drag a right-to-left crossing box in **Select** before choosing **Stretch**. The box determines which vertices move. Objects selected individually or by a left-to-right containment window move as a whole.

Closed polylines, splines and Bézier curves stay closed. Stretching a Bézier anchor moves its attached handles once, even when the box includes both. A rectangle stays a rectangle when its corners still form right angles. A skewed rectangle becomes a closed polyline. Arcs and dimensions follow their defining points. A circle or ellipse moves by its center and text moves by its insertion point. Hidden and locked layers are skipped.

In the command bar or a script, enter two opposite box corners followed by a displacement or a pair of base and target points. An existing selection limits the operation to those objects. This example widens a rectangle by 10 units and moves the attached line endpoint with it.

```text
RECT 0,0 40,20
LINE 40,20 70,30
STRETCH 39,-1 41,21 @10,0
```

### Array

Select one or more objects on visible, unlocked layers. Choose **Modify → Array** or enter `ARRAY` (`AR`). Choose a pattern beside the command field. **Counts include the original selection.** For example, four items create three new copies of each selected object.

| Pattern | Placement |
| --- | --- |
| Linear | Set **Items**. Pick a base point and the corresponding point on the next item. You can also enter a displacement such as `@20,5` or a distance and angle such as `20<30` after the base point. |
| Rectangular | Set **Columns** and **Rows**. Pick opposite corners of one grid cell. The X distance sets the column spacing and the Y distance sets the row spacing. Use negative values to go left or down. |
| Circular | Set **Items** and **Sweep (°)**. Move the pointer to preview the pattern, then click the center. Positive angles turn counterclockwise and negative angles turn clockwise. Each copy rotates with the pattern. |

A full circle spaces items evenly without repeating the start. A partial sweep includes both endpoints. For example, three items over 180° appear at 0°, 90° and 180°.

The green preview shows the new objects. Each copy is independently editable and stays on its source layer. **Undo** removes the whole array in one step. A single array can add up to 10,000 objects and one million vertices.

In scripts, select the source objects first. This example creates six equally spaced holes around the origin.

```text
CIRCLE 30,0 2
SELECT LAST
ARRAY CIRCULAR 6 0,0
```

### Polygon

Choose **Insert → Polygon** or enter `POL`. Set **Sides** beside the command field. The default is six and the range is 3 to 1024.

| Mode | Pick two points | Example |
| --- | --- | --- |
| Inscribed (default) | Center, then a vertex | `POL 6 0,0 40` places all six corners 40 units from the origin. |
| Circumscribed | Center, then a side midpoint | `POL 4 CIRCUMSCRIBED 0,0 20` draws a square 40 units across. |
| Edge | Start, then end of the first side | `POL 5 EDGE 0,0 30,0` draws a pentagon above the edge. Reverse the picks to draw below it. |

After the first pick, aim and type a radius or edge length. Press **Tab** to set the angle in degrees, then **Enter** to finish. You can also change the side count while previewing the shape.

The result is one closed polyline. Dragging a vertex edits that corner independently. Use **Explode** to turn the sides into separate lines.

### Ellipse

Choose **Insert → Ellipse** or enter `EL`. Pick the center, then the tip of the first axis. Move the pointer to preview the ellipse and click to set the second radius. Only the perpendicular distance from the first axis counts. Either radius can be longer.

For exact dimensions, enter `ELLIPSE 0,0 40 20 30`. This draws an 80 by 40 ellipse centered at the origin and rotated 30° counterclockwise. Omit the angle for a horizontal first axis. You can also use three points, such as `EL 0,0 40,0 10,20`.

Drag the center grip to move the ellipse or an axis grip to resize it. **Properties** shows both radii, rotation, perimeter and area.

### Elliptical arc

Choose **Insert → Elliptical arc** or type `EA`. Pick the center, the first axis tip and the perpendicular extent, just as for an ellipse. Pick a start direction and an end direction. The green preview follows the ellipse counterclockwise between the two picks. To go clockwise, type a negative sweep instead of picking the end.

For an upper half ellipse, enter `EA 0,0 40 20 0 180`. Change `180` to `-180` for the lower half. Append `30` to rotate the entire shape by 30°.

The full syntax is `ELLIPTICALARC center radiusX radiusY start sweep [rotation]`. Start and sweep are parameters in degrees. Imagine marking the angles on a circle before stretching it into the ellipse. The first axis tip is 0° and the perpendicular tip is 90°. At 45° the point is about 70.7% of the way along each radius. The sweep must be nonzero and smaller than 360° in magnitude.

Drag the center grip to move the arc or either endpoint grip to change its span. Use **Properties** to resize either radius, rotate the axes, edit the start and sweep, or read the arc length.

### Bézier

Choose **Insert → Bézier** or type `BZ`. Pick the start point, the first handle, the second handle and the endpoint. The fourth pick finishes the curve. Press **Backspace** or type `BACK` to remove the last pick. **Escape** cancels.

Try `BZ 0,0 0,40 60,40 60,0`. The curve starts at the origin, reaches its highest point at `30,30` and ends at `60,0`. The two handles at height 40 control how the curve leaves the start and approaches the end. Use [Spline](#spline) when the curve should pass through every point you pick.

Select the curve to see its square anchors, round handles and dashed guide lines. Drag a handle to change its direction or reach. Drag an anchor to carry the attached handles with it. For precise edits, use Properties or a command such as `SET V2Y 50`.

Pick the starting point again as the endpoint to make a loop. Use **Join** to connect open Bézier curves into a longer editable path. **Endpoint** snaps to anchors and **Midpoint** snaps halfway through each span's parameter range. The handles are available as grips when selected.

### Spline

Choose **Insert → Spline** or type `SP`. Pick at least three distinct fit points. The preview passes through your picks and updates as you move the pointer. To enter a distance, use the straight-line distance from the last fit point.

- **Enter**, right-click or double-click the final point to finish.
- **Ctrl+Enter** or `CLOSE` joins the ends with a smooth curve. Picking the first point again and finishing also closes it.
- **Backspace** or `BACK` removes the last point. **Escape** discards the unfinished curve.

Try `SP 0,0 20,30 50,10 80,20`. Select the spline and drag a grip to reshape the nearby spans, or edit the point coordinates in Properties. Length follows the curve. Closed splines also report area.

**Endpoint** snaps to fit points. **Midpoint** snaps halfway through each span's cubic parameter. **Nearest**, **Tangent** and **Perpendicular** follow the curve. **Intersection** works with straight edges, circles, ellipses, arcs, splines and Bézier curves.

### Arcs and polylines

On the **Insert** ribbon, use the arrow beside **Arc** to choose a point order and start drawing. DatumForge remembers your choice for the **Arc** button, keyboard shortcut, and `arc` command.

- **Start → End → Mid** (default) fixes both endpoints first. Move the pointer to bend the arc, then pick a point on the curve.
- **Start → Mid → End** fixes the start and a point on the curve first. Move the pointer to place the end.

**Mid** can be anywhere along the curve. Click or enter coordinates for each point. Relative coordinates use the last accepted point. After the second pick, the preview shows the radius and signed sweep. Switching the order keeps your picks and changes how the second point is used. If a point repeats an earlier pick or all three points lie on one line, choose another point to continue.

The **Polyline** tool keeps accepting vertices and previews both its committed segments and the pending segment. Press **Enter**, double-click the final vertex, or right-click to finish the polyline. Press **Escape** to discard the unfinished polyline. A polyline requires at least two distinct vertices.

**Backspace** removes the last vertex and moves the starting point for the next segment back one step. If you're entering a distance, Backspace edits the number first. After three distinct vertices, press **Ctrl+Enter** to connect back to the first vertex and finish. Both shortcuts work on the canvas and in an empty command bar. You can also type `BACK` or `CLOSE` during interactive polyline construction. The finished polyline takes one Undo step.

### Linear dimensions

**Center marks and centerlines.** Select circles or arcs and choose **Annotate → Mark** to add crosses in one undo step. **Centerline** connects two circular centers or bisects two parallel lines. The annotations use the current layer and stay independent of the source geometry. Without a selection, pick a center and one arm tip for a mark, or two endpoints for a centerline. Try `CENTERMARK 0,0 8,0` and `CENTERLINE -50,0 50,0`. Drag a mark's center to move the cross or its tip to resize and rotate it.

**Leaders and hole callouts.** Choose **Annotate → Leader**, pick the arrow tip and the bend, then type a note and press **Enter**. Or enter `LEADER 0,0 30,15 "Finish edge"`. To label holes, select one or more equal circles first, choose **Leader** and pick the landing outside the nearest circle. The same selection accepts `LEADER 30,15`. The arrow follows the linked rim while the landing stays in place. Resizing all the holes together updates the diameter. If a hole is erased or the diameters diverge, the callout detaches and keeps its last measurement. Changing the diameter manually with `SET DIAMETER 5` can also detach it. See [linking and repairing leaders](mechanical.md#dimensions-and-leader-placement).

Use **Annotate → Style** to change existing and future dimensions in this drawing. **Classic** keeps open arrows and units. **Technical** uses filled arrows, hides length units and centers linear measurements in the line when they fit. Choose **Auto** or a fixed precision from zero to twelve decimal places. Undo and Redo include style changes. SVG export uses the drawing style, and opening the SVG as a new drawing restores it. Import into an existing drawing follows its style.

Auto normally shows up to three decimal places. Below 0.1 it keeps up to three significant digits, switching to scientific notation when those would need more than twelve places. Fixed precision retains trailing zeros. If a nonzero measurement would read as zero, the label falls back to Auto, so a 0.4 mm feature in a meter drawing reads `0.0004 m` even at three fixed places. Use Properties or `MEASURE` for the full value.

DatumForge uses the drawing's lettering family for text, dimensions and leaders. Older drawings and missing families use the bundled osifont, with Inter as fallback. Single-line text with a stored width keeps that width when opened, so lettering measured with an earlier font may appear slightly stretched or compressed.

**Label height** in **Annotate → Style** controls both dimension and leader lettering. The default is 3.5 mm. Labels scale with zoom like regular text. In a drawing that uses meters, the default label reaches a font size of 35 pixels at maximum zoom (1,000,000%). The viewport hides text smaller than 0.5 pixels and caps the font size at 2,048 pixels. SVG uses the specified physical height. The viewport and SVG use natural character widths, so a viewer that substitutes a different font may show slightly wider or narrower labels.

Labels stay anchored when you zoom or pan, even when they overlap. Dimension text sits 1.5 mm clear of the line or arc. Inline text has 1 mm of space on each side. Leaders and external radial dimensions use a 3 mm horizontal extension. Leader text starts 1 mm beyond that extension. The viewport uses 1 mm of padding around labels for the background and selection.

Hover over or click any part of a leader, including the arrowhead and horizontal extension, to highlight or select the annotation. This also works for hole callouts and radius and diameter dimensions. For linear and angular dimensions, you can pick the dimension line or arc, either arrowhead, and the full length of either extension line.

Dimension and leader arrowheads scale with zoom from a physical length of 2.5 mm, matching SVG export. On short spans, arrowheads shrink to at most one third of the dimension line or arc length, or half the distance from a leader's tip to its bend.

Linear extension lines leave a 1 mm gap at the measured point and extend 1.5 mm beyond the dimension line. When the point is 2 mm or less from the dimension line, a short mark extends 1.5 mm on each side instead. Angular dimension arms extend 1.5 mm past the reference point or the arc, whichever is farther from the vertex. These distances scale with zoom and match SVG export.

On **Annotate**, choose a dimension tool and pick two reference points. Move the pointer to preview the dimension line, extension lines, arrows and label. Click to place it, type a signed offset and press **Enter**, or press **Enter** with an empty input to put the line through the first point. **Esc** cancels an unfinished dimension. Each finished dimension takes one Undo step.

For a row of holes, turn on **Chain** beside the command field. Place the first dimension normally, then click each remaining center once. Horizontal and vertical spans share the first dimension line. Aligned spans reuse its signed offset as the path turns. **Enter** or **Esc** finishes the chain and keeps the spans already placed. Turn off **Chain** to resume individual placement.

| Tool | Command | Measurement | Positive offset from the first point |
|---|---|---|---|
| Aligned | `DIMALIGNED` (`DAL`, `DIM`) | Distance between the two points | Left when looking from the first point toward the second |
| Horizontal | `DIMHORIZONTAL` (`DHO`) | Absolute difference in X | Up |
| Vertical | `DIMVERTICAL` (`DVE`) | Absolute difference in Y | Right |

Use a negative offset for the opposite side. A placement point controls the perpendicular offset only. The measured span must be nonzero. If the second point gives a zero span, choose another point. Grid and object snaps apply during placement. Ortho and Polar tracking apply when choosing the second point.

This script measures the same diagonal three ways. The labels show 500, 400 and 300 in the drawing's units.

```text
LINE -200,-150 200,150
DAL -200,-150 200,150 80
DHO -200,-150 200,150 0,-210
DVE -200,-150 200,150 275,0
```

Click a dimension label, dimension line or extension line to select it. Edit **Offset** in Properties or use `SET OFFSET -15` to reposition it. When both points match unique features in the same view or on the ungrouped drawing, the dimension follows those features. Check **Linked** in Properties. Use [Link dimensions](mechanical.md) to choose between overlapping sources. Rotate and Mirror transform the measurement axis along with the points.

### Radius and diameter dimensions

| Annotate tool | Command | Pick | Example label |
|---|---|---|---|
| Radius | `DIMRADIUS` (`DRA`) | Circle or arc | R25 mm |
| Diameter | `DIMDIAMETER` (`DDI`) | Circle | Ø50 mm |

Pick a curve within 12 screen pixels or select one before starting the tool. A visible curve on a locked layer can supply the measurement. DatumForge places the annotation on the active editable layer.

Move the pointer to preview the dimension. Click to place the label inside or outside the curve, type a placement point, or press **Enter** for automatic placement. Relative coordinates start at the center. For an arc, moving beyond the sweep keeps the arrow on the nearer endpoint and preserves the label's distance from the center. **Esc** cancels a pending placement.

Commands and scripts accept an object name or drawing number followed by an optional placement point. Omitting the point chooses a diagonal direction on a circle or the middle of an arc.

```text
ARC Bend = START -180,-135 MID -305,-10 END -55,-10
CIRCLE Bore = 155,-10 125
DRA Bend -300,150
DDI Bore 275,150
```

Click the label or leader to edit the dimension in Properties. The label coordinates control the leader, and changing them leaves the measured size intact. The dimension follows the picked curve. Select it and use `DRAFT UNLINK` to freeze its measurement.

### Angular dimensions

Choose a tool on **Annotate → Dimensions**.

| Tool | Command | Picks |
| --- | --- | --- |
| Angular | `DIMANGULAR` (`DAN`) | Two visible lines, then a point in the angle to measure. |
| 3 Points | `DIMANGULAR3P` (`DAN3`) | First ray point, vertex, second ray point, then arc placement. |

**Angular** accepts one or two preselected lines. The lines may meet beyond their endpoints. Parallel or coincident lines have no unique vertex. Move around the intersection to preview each of the four sectors. You can measure lines on locked layers and place the annotation on the active editable layer.

With **3 Points**, place the arc inside the smaller angle or move outside it for a reflex angle. Opposite rays give 180°. Each ray needs a point distinct from the vertex.

Click to set the arc radius and sector, or aim and type a positive radius. Relative placement coordinates start at the vertex. **Enter** chooses automatic placement and **Esc** cancels. The degree label sits at the middle of the arc.

In the command bar or a script, `DAN` accepts either two line references or three points. The optional final argument is a placement point or radius. Without a placement point, the command uses the smaller angle between the rays. For lines, the default rays point toward the farther endpoints. Omitting the radius uses 60% of the shorter ray length.

```text
LINE BaseEdge = 0,0 40,0
LINE Slope = 0,0 30,30
DAN Acute = BaseEdge Slope 20,10
DAN Obtuse = BaseEdge Slope -10,20
DAN3 Reflex = 70,0 60,0 60,10 55,-5
MEASURE ANGLE Reflex
```

These examples produce 45°, 135° and 270°. Select the arc, a ray or the label to edit the annotation in Properties. Two-line angles follow the intersection and the selected rays. Making the lines parallel freezes the last valid measurement. Three-point angles start unlinked.

### Text

Choose **Annotate → Text** and pick an insertion point. Type in the editor beside the point to preview the lettering. The two **Align** lists place the point horizontally (Left, Center, Right) and vertically (Bottom, Middle, Top) within the text box. Set **Height** in drawing units. You can change all three settings while previewing.

To center a label inside a display opening, choose **Center** and **Middle**, snap to the rectangle center and type the label. For a legend above a switch, choose **Center** and **Bottom** and pick the gap above the switch.

For existing labels, select one or more text objects and choose **Properties → Alignment**. Each label previews around its own insertion point. Choose **Apply** to commit or **Cancel** to revert. To center an older label in an opening, apply **Middle Center**, then drag its grip to the opening's center.

For both text and leader notes, click another location to reposition the draft. **Place** or **Enter** creates the annotation. **×** or **Esc** discards it. The command field shares the draft. A command name such as `line` remains literal text. Placed text supports selection, transformations, undo and redo.

### Edit compatibility

| Object | Split and Trim | Extend | Offset | Fillet and Chamfer | Join | Explode |
| --- | --- | --- | --- | --- | --- | --- |
| Line | Yes | Yes | Yes | Pair | Yes | — |
| Open polyline | Yes | Yes | Yes | Corner or pair¹ | Yes | Lines |
| Closed polyline, polygon or rectangle | Yes | Boundary | Yes | Corner | — | Lines |
| Arc | Yes | Yes | Yes | — | Yes | Lines² |
| Circle | Yes | Boundary | Yes | — | — | Two arcs |
| Ellipse | Elliptical arcs | Boundary | Polyline² | — | — | Lines² |
| Elliptical arc | Yes | Yes | Polyline² | — | Yes | Lines² |
| Bézier | Yes | Boundary | — | — | Open only | Spans or lines⁴ |
| [Hatch](mechanical.md#hatching-and-plate-sections) | — | — | — | — | — | Lines or solid boundaries |
| Spline | Trim boundary | Boundary | — | — | Open only³ | Lines³ |

¹ A two-vertex polyline can pair with a line or another two-vertex polyline. Longer polylines use their own corners.

² The drawing stores these results as straight segments. The editor keeps the cut points and samples at intervals of at most 0.5° of curve parameter. Using an ellipse as a cutting edge or extension boundary leaves it intact. **Undo** restores the original geometry in one step.

³ Join and Explode approximate spline spans with straight segments, adding more where the curve bends. Undo restores the original spline.

⁴ Exploding a joined Bézier path separates its cubic spans. Exploding a single span approximates it with lines.

### Split

Select one object on a visible, unlocked layer and choose **Modify → Split** or enter `SPLIT` (`SPL`). You can assign a keyboard shortcut in Settings.

| Selected object | Where to cut | Result |
| --- | --- | --- |
| Line or arc | One point between the endpoints | Two lines or two arcs |
| Bézier | One interior point for an open curve or two points on a loop | Two editable Bézier curves that preserve the original shape |
| Open polyline | One interior point, including an existing vertex | Two open polylines |
| Circle | Two distinct points on the rim | Two arcs, starting counterclockwise from the first pick |
| Elliptical arc | One interior point | Two elliptical arcs on the same ellipse |
| Ellipse | Two distinct points on the rim | Two editable elliptical arcs |
| Rectangle or closed polyline | Two distinct points on the boundary | Two open polylines following the stored path |

Move the cursor near the selected object. Split uses a snap on that object when available, otherwise it projects the pointer onto the path within 12 screen pixels. Green and gold show the two pieces before the final click. You can also enter exact coordinates in the command bar. For a closed shape, **Esc** cancels the first pick and lets you start again.

Both pieces stay on the original layer, with no gap. The first keeps the original ID and any command name. The second gets a new ID immediately after it in drawing order, so later object numbers can change. One **Undo** restores the original. Text and dimensions cannot be split. Endpoints, duplicate picks, off-path coordinates and cuts too small to represent leave the drawing unchanged.

### Trim

Select one line, arc, polyline, Bézier curve, rectangle, ellipse or circle on an editable layer. Choose **Modify → Trim** or enter `TRIM` (`TR`). Move over the portion to remove. Red shows what will be removed and green shows what will remain. Click to apply or press **Esc** to return to Select. You can assign a shortcut in Settings.

Trim projects the pointer onto the selected path within 12 screen pixels. It ignores grid and object snaps so you can choose either side of a nearby intersection. In the command bar, enter a point on the desired portion, away from the intersection itself.

- On an open path, picking an end removes it up to the nearest intersection. Picking between intersections leaves two separate objects.
- A closed path needs at least two distinct intersections. A circle becomes an arc. A rectangle or closed polyline becomes an open polyline. An ellipse becomes an elliptical arc.
- Other visible lines, arcs, circles, ellipses, rectangles, splines, Bézier curves and polylines act as cutting edges, including those on locked layers. Cutters remain unchanged. Trim uses their drawn extents. Hidden geometry, text, dimensions and coincident stretches do not supply cutting points.
- A failed pick leaves the drawing unchanged. The first retained piece keeps its ID, layer and command name. A second piece gets a new ID immediately after it in drawing order. One **Undo** restores the original.

Use `TRIM point BY cutter [cutter ...]` to limit the cutting edges to named objects or current drawing numbers. For example, this script removes the middle ten units of a line.

```text
LINE Rail = 0,0 20,0
CIRCLE Rim = 10,0 5
SELECT Rail
TRIM 10,0 BY Rim
```

### Extend

Select one line, arc or open polyline on an editable layer. Choose **Modify → Extend** or enter `EXTEND` (`EX`). Hover over the half of the path you want to lengthen. The green preview shows the added portion and a ring marks the new endpoint. Click to apply or press **Esc** to cancel. You can assign a shortcut in Settings.

Extend picks within 12 screen pixels of the selected path, independently of grid and object snaps. The halfway point is measured along the path and belongs to the end half. For an exact choice, enter `START` or `END` while the tool is active.

- A line continues straight. On a polyline only the first or last segment grows. An arc follows the same circle or ellipse and direction and must stay short of a full turn.
- The first intersection ahead wins. Other visible lines, polylines, splines, Bézier curves, rectangles, arcs, ellipses and circles supply boundaries, including objects on locked layers. Only the drawn portions count. Hidden objects, coincident stretches and intersections at the current endpoint are skipped.
- If no boundary lies ahead, the drawing stays unchanged. Try the other end or choose specific boundaries. A successful edit keeps the object's ID and layer and takes one Undo step.

To restrict the search, follow the pick with `TO` and one or more names or drawing numbers. `BY` also works. This script extends the line to the near side of the circle at `15,0`.

```text
LINE Arm = 0,0 10,0
CIRCLE Rim = 20,0 5
SELECT Arm
EXTEND END TO Rim
```

### Offset

Choose **Modify → Offset** or enter `OFFSET` (`O`). Pick one line, polyline, rectangle, circle, ellipse or arc on a visible, unlocked layer. You can also select the object first.

Type a positive distance in drawing units. Move the pointer to either side to preview the copy in green. Click to place it. You can also press **Enter** to keep the distance while choosing a side, then click or enter a point in the command bar. **Esc** clears a pending distance. The side pick ignores grid and object snaps.

- For a line or open polyline, pick beside the nearest segment. Parallel segments meet at sharp corners.
- For a rectangle or closed polyline, pick inside to shrink or outside to expand. A circle or arc keeps its center. Pick inside its radius for a smaller copy.
- An ellipse produces a closed polyline and an elliptical arc produces an open one. Its vertices follow the specified distance perpendicular to the curve. For an inward copy, use a distance smaller than the shorter radius squared divided by the longer radius. Larger distances can cause cusps or loops.
- The original stays in place. The copy gets a new ID on the original layer. **Undo** removes the copy in one step.
- Self-intersecting paths, collapsed edges, crossed edges and nonpositive radii are rejected. Try a smaller distance or the other side.

This script creates a second rail 5 units above the first. The point `20,1` chooses the side. The distance controls the spacing.

```text
LINE Rail = 0,0 40,0
SELECT Rail
OFFSET UpperRail = 5 20,1
```

### Fillet

Choose **Modify → Fillet** or enter `FILLET` (`F`). Select a rectangle, an open or closed polyline, or two straight lines on visible, unlocked layers. You can also select the geometry before starting the tool.

Type a positive radius in drawing units. The green preview shows the retained geometry and tangent arc. Click to apply, or press **Enter** to keep the radius and then click or enter a point. The corner pick ignores snaps. **Esc** clears a pending radius. **Undo** restores the original geometry in one step.

**Rectangles and polylines.** Click on or near the vertex to round. The nearest vertex must be unambiguous. Open endpoints and straight-through vertices have no corner to round. Try a smaller radius if the arc would consume an adjacent segment or intersect another edge of the path.

A rectangle or closed polyline becomes one open polyline with a separate arc joining its ends. An open polyline becomes two polylines joined by a separate arc. The first remaining polyline keeps the original ID. All pieces stay on the original layer. To round another corner, select the polyline containing it.

Use `FILLET radius cornerPoint` with a selection, or specify the target by name or drawing number. This script rounds the upper-right corner of a rectangle and the bend in an open polyline.

```text
RECT Frame = 0,0 40,30
FILLET Frame 5 40,30
PL Rail = 50,0 70,0 70,20
FILLET Rail 3 70,0
```

**Two lines.** Pick inside the corner you want to keep. At a crossing, move between the four corners to see which ends will stay. For lines separated by a gap, imagine their intersection and pick between the two lines on the side where they are drawn. Fillet trims or extends each line to the arc. If the radius would consume a line, try a smaller value. Parallel lines and picks exactly on either line cannot define a corner.

Both lines keep their IDs and layers. The arc is a separate object on the layer of the earlier line in drawing order. This script names the new arc `Join`. It touches the lines at `5,0` and `0,5`.

```text
LINE Base = 0,0 40,0
LINE Upright = 0,0 0,30
FILLET Join = Base Upright 5 1,1
```

### Chamfer

Choose **Modify → Chamfer** or enter `CHAMFER` (`CHA`). Select one rectangle, one open or closed polyline, or two straight lines on visible, unlocked layers. You can also select them first.

Type `5` to measure 5 drawing units along each edge from the corner. For different distances, type `5x3` or press **Tab** after the first distance and type the second. Move the pointer to preview the bevel in green. Click to apply, or press **Enter** to keep the distances and then enter a point. **Esc** clears pending distances. **Undo** restores the original geometry in one step.

**Rectangles and polylines.** Pick near one vertex. The first distance follows the incoming edge and the second follows the outgoing edge in the path’s stored order. The bevel replaces that vertex with two points. An open polyline stays open. Rectangles and closed polylines remain one closed polyline. The path keeps its ID and layer, so you can chamfer another corner by using the same name.

**Two lines.** Pick inside the corner to keep. Chamfer trims or extends the lines to meet a new line on the first line’s layer. The distances follow the order you pick the lines in the tool or name them in a command. If you select both together or before starting the tool, they follow drawing order.

Each adjacent edge must have some length left after the cut. Choose a smaller distance if the bevel would cross another edge. Parallel lines, picks directly on either line, open endpoints and straight-through vertices cannot define a corner.

Use `CHAMFER 5 1,1` with a selection, or specify the target by name or drawing number.

```text
RECT Frame = 0,0 40,30
CHAMFER Frame 5x3 0,0
CHAMFER Frame 4 40,30
PL Rail = 50,0 70,0 70,20
CHAMFER Rail 3 70,0
LINE Base = 80,0 120,0
LINE Upright = 80,0 80,30
CHAMFER Bevel = Base Upright 5x3 81,1
```

### Join and Explode

Choose either tool on **Modify**, select the objects and press **Enter**. If the required objects are already selected, the edit happens immediately. Each operation takes one undo step.

**Join** (`J`) combines two or more lines, arcs, open polylines, open splines or open Bézier curves. Pick them in any order. Their endpoints must form a single chain or loop. Join matches endpoints within `0.00000001` drawing units and rejects gaps, branches and duplicate segments. The result keeps the ID, layer and direction of the earliest selected object in drawing order.

Joining only Bézier curves preserves their controls and creates one editable path. Shared anchors carry both handles. Connected arcs on the same circle form one arc or a full circle. Elliptical arcs with identical center, first axis tip and second radius can rejoin into an elliptical arc or full ellipse. Other chains produce a polyline, closed if the chain forms a loop. Mixed paths approximate each arc, spline or Bézier curve with straight segments. For example, joining a fillet to its two lines makes a single editable polyline.

**Explode** (`X`) turns each selected polyline or rectangle into one line per edge, including the closing edge. A circle produces two semicircular arcs. Splines, arcs and ellipses produce individual straight segments, 720 for a full ellipse. The first piece keeps its source ID. All pieces stay on their original layer. Joining the four edges of a rectangle produces a closed polyline.

You can supply object names or drawing numbers directly, or use `JOIN` and `EXPLODE` with the current selection. This example joins three edges, then separates them again.

```text
LINE Base = 0,0 40,0
LINE Side = 40,30 40,0
LINE Top = 40,30 0,30
JOIN Outline = Top Base Side
EXPLODE Outline
```

## Type a radius or distance

After you pick the first point, type a positive number directly on the canvas. The preview updates as you type. Press **Enter** or click to accept it.

- **Ellipse** — Click the center, type the first radius and optionally press **Tab** to enter an angle. Press **Enter**, type the second radius and press **Enter** again.
- **Circle** — Click the center, type `12.5`, and press **Enter** for a radius of 12.5 drawing units. You can leave the pointer at the center.
- **Line** and the three linear dimension tools — Click the start, point in the desired direction, type `80`, and press **Enter**. You can still change direction while the length is fixed.
- **Bézier** — Enter the distance from the preceding pick to the next handle or endpoint.
- **Spline** — Enter the distance to the next fit point.
- **Polyline** — Enter a length for each segment. Press **Enter** again with no number pending to finish.
- **Move** and **Copy** — Select geometry, choose a base point, then aim and type the displacement distance.

The green **Typed** crosshair marks the endpoint at the entered distance. When an object snap sets the angle, its gold symbol stays on the geometry. **Ortho** and **Polar** use a gold ring at the tracked point. The **Aim** row gives the direction source and its coordinates. A dotted guide extends to that point if it lies beyond the endpoint.

With free aiming the direction follows the white mouse pointer. Grid rounding is skipped during distance entry, so the endpoint can fall between grid lines.

Use **Backspace** to edit the number. **Escape** clears the number and keeps the first point. Press **Escape** again to cancel the operation. On the canvas, both a decimal point and a decimal comma work. In the command bar use a decimal point, since a comma separates coordinates. For directional distances, keep the pointer in the viewport when pressing **Enter**.

## Type a rectangle's width and height

Pick the first corner with **Rectangle**. Point toward the opposite corner, type the width, press **Tab**, then type the height. For example, `80` → **Tab** → `40` makes an 80 by 40 rectangle in drawing units. Press **Enter** or click to place it.

- **Tab** switches between width and height. The active value is green. Press **Tab** before typing to start with height. When you return to a value, typing replaces it and **Backspace** removes its last digit.
- Both sizes must be positive. The pointer chooses which side of the first corner to draw on. Moving it across the corner changes direction while keeping your typed sizes. If you leave one size blank, the mouse sets that side using grid and object snaps.
- You can also enter `80x40` in the command bar. Without a pointer direction, the rectangle extends right and up. Use `@-80,40` for an explicit displacement left and up.
- Press **Escape** to clear both sizes and keep the first corner. Press it again to cancel the rectangle.

## Type an angle

After picking the first point, use **Tab** on the canvas to enter an angle in degrees. Zero points right, 90° points up, and negative angles run clockwise.

Press **Tab** or **Shift+Tab** to switch between length and angle as often as you like. The active value is green. Typing replaces the selected value and **Backspace** edits it one character at a time. The other value stays fixed. If you leave the angle blank, press **Tab** again to return to aiming with the mouse.

- **Set both length and angle.** Type `50`, press **Tab**, type `30`, then press **Enter**. You can also type `50<30` directly on the canvas or in the command bar. The pointer can stay at the start point.
- **Set only the angle.** Press **Tab** first and type `-30`, or type `<-30` or `-30°`. The endpoint stays on that ray. Its distance from the start follows the distance to the mouse. Click or press **Enter** to accept.
- **Rotate a selection.** After choosing the reference point, type `-22.5` and press **Enter** to turn the selection clockwise by 22.5° from its current orientation.

Direction entry works with **Line**, **Polyline**, **Spline**, **Bézier**, the three linear dimension tools, **Move**, **Copy**, and the **Mirror** axis. Each new polyline segment starts at the last vertex and uses the same horizontal zero direction. A typed angle overrides snapping and tracking for this point only. **Escape** clears both values while keeping the reference point.

## Command and coordinate entry

At the end of a command prefix, **Tab** completes a unique match. For example, type `DRA`, press **Tab**, type `AXI` and press **Tab** to see the axial section arguments. The command bar also offers selection filters and object types. Combine filters with `SELECT TYPE Circle LAYER "Outer rims"`. Hidden objects are excluded, and a failed search keeps the current selection.

The command bar below the viewport accepts tool names, distances, angles, and precise points. Press **Enter** to submit an entry.

Press **Ctrl+L** to move between the canvas and the command bar. You can change this shortcut in Settings. Use **Up** and **Down** or the history button beside **Enter** to recall and edit a previous entry. Press **Down** past the most recent entry to restore your draft. Each open drawing keeps up to 20 distinct successful single-line entries in memory. Multiline scripts and literal labels entered after placing a text point stay out of history.

With **Select** active and the command bar empty, press **Space** on the canvas to restart the last interactive tool with the current selection. Switching drawings clears the repeat shortcut's memory. Space skips Erase, Join, Explode and complete command lines. During target selection it still confirms your picks.

- Absolute Cartesian point: `100,50`
- Relative Cartesian point: `@25,-10`
- Relative polar point: `@50<30` (distance 50 at 30 degrees)

Relative points use the active tool's current reference point as their origin—the previous vertex while drawing a polyline. Typed coordinates are exact and therefore do not pass through grid or object snapping.

While the Text tool is waiting for content, the command bar accepts the entry literally instead of interpreting it as a command or coordinate.

For a polyline, submit each vertex as a coordinate and then submit an empty command line to finish it.

Commands include `select` (`sel`), `line` (`l`), `polyline` (`pl`), `spline` (`sp`), `bezier` (`bz`), `polygon` (`pol`), `circle` (`c`), `ellipse` (`el`), `ellipticalarc` (`ea`), `arc` (`a`), `rectangle` (`rect`), `text` (`t`), `dimension` (`dim`, `dimaligned`, `dal`), `dimhorizontal` (`dho`), `dimvertical` (`dve`), `dimradius` (`dra`), `dimdiameter` (`ddi`), `move` (`m`), `copy` (`co`), `rotate` (`ro`), `scale` (`sc`), `mirror` (`mi`), `split` (`spl`), `trim` (`tr`), `extend` (`ex`), `erase` (`e`), `undo` (`u`), `redo`, `grid`, `ortho`, `polar`, `snap`, and `osnap`.

## Complete single-line commands

Type a complete command in the command bar and press **Enter** once. For example, `CIRCLE 0,0 R65` draws a circle immediately. Entering `CIRCLE` alone still starts interactive picking. Command names, aliases and option keywords ignore case.

Enter one command per line. Use a decimal point for fractions, a comma between coordinates and spaces between arguments. Start with an absolute point. Subsequent points can use `@dx,dy` or `@distance<degrees` relative to the preceding point. Complete commands ignore the pointer and snapping. A rejected line stays available for correction and preserves an unfinished construction. A successful construction or transform returns to Select.

### Draw

| Example | Result |
| --- | --- |
| `LINE -65,0 65,0` | Draw a horizontal diameter. |
| `L 5,0 30<90` | Draw a 30-unit line pointing up. |
| `POLYGON 6 0,0 40 30` | Draw a regular hexagon with its first vertex 40 units from the origin at 30°. See [Polygon](#polygon) for the other modes. |
| `EA 0,0 40 20 0 -90 30` | Draw a clockwise quarter of an ellipse rotated 30°. |
| `ELLIPSE 0,0 40 20 30` | Supply center, first radius, second radius and optional angle in degrees. |
| `CIRCLE 0,0 R65` | Supply a radius as `R65`, `65`, `RADIUS 65` or a point such as `0,65`. |
| `RECT 10,20 80x40` | Extend right and up. Use `RECT 10,20 @-80,40` for another quadrant. |
| `BZ 0,0 0,40 60,40 60,0` | Draw a [Bézier curve](#bézier) using a start point, two handles and an endpoint. |
| `SP 0,0 40,0 20,30 CLOSE` | Draw a [spline](#spline) through three points and close it smoothly. |
| `PL 0,0 40,0 20,30 CLOSE` | Join three vertices and return to the start. Omit `CLOSE` for an open polyline. |
| `ARC -5,0 5,0 0,5` | Use the current three-point order. The default takes start, end, then a point on the arc. |
| `ARC START -5,0 MID 0,5 END 5,0` | Specify the order for this arc only. `START … END … MID …` also works. |
| `ARC CENTER 32.5,0 START 0,65 END -40.17220926874,0` | Draw the shorter arc about the given center. Append `CW` or `CCW` to choose a direction. Both endpoints must have the same radius. |
| `DIM 0,0 3,4` | Create an aligned dimension measuring five units. |
| `DAL 0,0 40,30 10` | Measure 50 units and offset the aligned line by 10. |
| `DHO 0,0 40,30 5,-10` | Measure 40 units on a horizontal line at Y = −10. |
| `DVE 0,0 40,30 55,0` | Measure 30 units on a vertical line at X = 55. |
| `DRA #001 30,40` | Measure a circle or arc radius and aim the label toward 30,40. |
| `DDI #002` | Measure a circle diameter with automatic placement. |
| `TEXT 40,30 "DISPLAY" HEIGHT 10 ALIGN CENTER VALIGN MIDDLE` | Center a label on (40,30). Height, rotation and both alignment options can appear in any order. |

Use double quotes around text or layer names containing spaces. Inside a quoted value, type two double quotes for one literal quote. For example, `TEXT 0,0 "Point ""A"""` displays **Point "A"**. When the interactive Text tool is already waiting for content, the next entry remains literal.

Text defaults to height 12, zero rotation and the lower-left corner. Combine `ALIGN LEFT|CENTER|RIGHT` with `VALIGN BOTTOM|MIDDLE|TOP`. Both axes turn with `ROTATION` in degrees. The desktop stores the measured line box so the insertion point stays fixed when you edit the content, height or rotation. Scripts running without a font measurement service use estimated sizes. Older labels keep their original lower-left insertion point.

### Select and edit

Select objects on the canvas or enter `SELECT ALL`, `SELECT LAST`, `SELECT NONE` or `SELECT name` for a [named object](#named-geometry-and-construction-functions). Combine references with spaces, as in `SELECT #018 #019` or `SELECT Pilot #019`. Repeated references count once. Invalid or hidden references leave the selection unchanged. Locked objects can be selected for inspection and stay protected from edits. Each completed geometry edit takes one undo step.

Typed rotations and scale factors use the entered value directly. Quarter turns use exact axis directions. For repeated placements, use an array to compute each position from the original geometry. Repeated individual transformations can accumulate rounding error, particularly far from the origin.

| Example | Result |
| --- | --- |
| `MOVE 0,0 @10,-5` | Move from a base point to a target. `MOVE @10,-5` uses the origin as the base. |
| `COPY @180,0` | Copy the selection 180 units to the right. The two-point form also works. |
| `ROTATE 90` | Rotate about the editable selection center. You can also give a reference point followed by degrees or a target point. |
| `SCALE 2` | Double the size about the selection center. Two points instead specify reference and target distances from that center. |
| `MIRROR 0,0 0,10` | Reflect across the line through the two axis points. |
| `STRETCH 39,-1 41,21 @10,0` | Move all editable vertices inside the box 10 units to the right. |
| `ARRAY LINEAR 4 @20,5` | Place four items with a step of 20 right and 5 up. Polar steps such as `@20<30` also work. |
| `ARRAY RECTANGULAR 4 3 20 -10` | Make four columns and three rows spaced 20 right and 10 down. |
| `ARRAY CIRCULAR 5 0,0 -180` | Place five items clockwise around the origin over a half turn. Omit the sweep for a full turn. |
| `SPLIT 5,0` | Divide a selected line from `0,0` to `10,0` at its midpoint. |
| `SPLIT 5,0 -5,0` | Divide a selected circle centered at `0,0` with radius 5 into two semicircles. |
| `TRIM 10,0` | Remove the portion containing the pick, bounded by the nearest visible intersections or an endpoint. |
| `TRIM 10,0 BY #002 #003` | Use only objects 2 and 3 as cutting edges. |
| `EXTEND 9,0` | Pick a point on the selected path to choose the end to lengthen. |
| `EXTEND START` | Continue from the first point to the nearest visible boundary. |
| `EXTEND END TO #002 #003` | Continue from the last point until it reaches object 2 or 3. |
| `OFFSET 5 20,1` | Copy the selected path 5 units toward the side containing `20,1`. |
| `FILLET #001 #002 5 1,1` | Round the corner between lines 1 and 2 containing the point `1,1` with radius 5. |
| `FILLET #001 5 40,30` | Round the vertex nearest `40,30` on rectangle or polyline 1 with radius 5. |
| `CHAMFER #001 #002 5x3 1,1` | Bevel the corner containing `1,1` at 5 units on line 1 and 3 units on line 2. |
| `JOIN #001 #002` | Combine connected lines or open polylines. |
| `EXPLODE #001` | Turn a rectangle or polyline into separate lines. |
| `CHA #001 5 40,30` | Cut 5 units back on both edges at the rectangle or polyline vertex nearest `40,30`. |
| `ERASE` | Remove the editable selection. Use `UNDO` or `REDO` to step through history. |

### Layers and drawing aids

- `LAYER CREATE "Compass arcs" COLOR #FFDA55 WEIGHT 0.35 TYPE Dashed` creates a layer and makes it current. All style options are optional. Line types are Continuous, Dashed, Dotted, DashDot and Center.
- `LAYER CURRENT "Layer 0"` switches to a visible, unlocked layer. Creating a layer and switching to a different layer each take one undo step. Undo the switch to restore the previous current layer.
- `LAYER MOVE "Compass arcs"` moves the editable selection to that layer in one undo step.
- `GRID OFF`, `SNAP ON`, `OSNAP ON`, `ORTHO OFF` and `POLAR ON` set explicit states. Omit `ON` or `OFF` to toggle. Enabling Ortho or Polar disables the other.

## Variables and expressions

Paste this example into the command bar and press **Enter**. It draws a circle, a horizontal diameter and one side of an inscribed regular pentagon. The last line displays the side length, about 76.41 drawing units.

```text
LET radius = 65
LET step = 360 / 5
CIRCLE 0,0 radius
LINE -radius,0 radius,0
LINE 0,radius radius*SIN(step),radius*COS(step)
CALC 2 * radius * SIN(step / 2)
```

| Input | Result |
| --- | --- |
| `LET width = 80` | Define a number or replace its previous value. |
| `LET width = width + 10` | Use the previous value in a new calculation. |
| `CALC SQRT(3^2 + 4^2)` | Display `5` without editing the drawing. |
| `VARS` | List the current variables and their values. |
| `RECT 0,0 (width)x(width / 2)` | Draw a rectangle half as tall as it is wide. |
| `CIRCLE width,0 R(width / 4)` | Calculate the center and radius. |
| `LINE 0,0 @width<360/8` | Draw a line at 45 degrees using relative polar input. |
| `TEXT 0,width "width" HEIGHT width/10` | Calculate placement and height. The label reads **width**. |

Use ASCII letters, digits and underscores for names, starting with a letter or underscore. Names ignore case. In a numeric field, `width` and `$width` mean the same thing. Use the dollar sign when a value entered alone would be a command alias, as in `$a` for a length instead of the Arc tool. Text and layer names stay literal.

Use spaces freely in `LET` and `CALC`. Within a drawing command, put expressions containing spaces in parentheses, for example `LINE (width / 2),0 width,0`. Use `×` or parentheses to separate rectangle dimensions unambiguously, as in `width×height` or `(width)x(height)`. You can also use expressions for interactive point and measurement entries, transform factors and angles, text rotation and layer weights.

### Math reference

- Numbers use dot decimals or scientific notation such as `2.5e-3`. Constants are `PI` and `TAU` (twice pi).
- Use `+`, `-`, `*`, `/`, `^` and parentheses. Write multiplication explicitly. Powers associate from the right, and `-2^2` means `-(2^2)`.
- Angles use **degrees**. Use `SIN`, `COS`, `TAN`, `ASIN`, `ACOS`, `ATAN` and `ATAN2(y, x)`.
- Other functions include `SQRT(x)`, `ABS(x)`, `ROUND(x)` (nearest integer, ties to even), `FLOOR(x)`, `CEIL(x)`, `MIN(a,b)`, `MAX(a,b)`, `HYPOT(a,b)` and `POW(base,exponent)`.
- Unknown names, division by zero, invalid function arguments and nonfinite results stop the command. A failed assignment keeps the previous value.

### Where variables live

Individual command-bar submissions share names until you switch drawings. Each multiline submission or script starts with a fresh set of names. Define all required values inside the script. **Resume** keeps the values and named objects from completed lines when the preceding text is unchanged. A successful script displays the last calculation, variable listing or inspection result alongside the completion count.

Variables are temporary and do not add undo steps. Drawing files store the resulting geometry. Changing a variable affects subsequent commands only. To resize the [pentagon example](../samples/regular-pentagon.dfscript), change `LET radius = 65` at the top and update the literal “65 mm” caption in step 01, then run it in a blank drawing.

## Named geometry and construction functions

Paste these commands together to construct the compass opening for a regular pentagon. The second circle is centered halfway along the right radius. Its left intersection with the horizontal axis gives P. The length AP is one side of the pentagon.

```text
POINT O = (0,0)
POINT A = (0,65)
POINT B = (65,0)
POINT M = MIDPOINT(O,B)
CIRCLE C1 = CENTER(O) THROUGH(A)
CIRCLE C2 = CENTER(M) THROUGH(A)
POINT P = INTERSECTION(C2,XAXIS,LEFT)
LENGTH S = DISTANCE(A,P)
LINE Chord = A P
CALC S
```

`POINT` remembers a location without adding a mark or an undo step. Use a named point wherever a command accepts coordinates, including when a tool is waiting for a point. `CALC P` displays the coordinates. `LENGTH` is an alias for `LET`. Use `VARS` to see numbers, points and named objects in the current scope.

To name an editable object, put `name =` before the usual arguments of `LINE`, `CIRCLE`, `ELLIPSE`, `ELLIPTICALARC`, `ARC`, `RECT`, `PL`, `SPLINE`, `BEZIER`, `POLYGON`, `TEXT`, `DIM`, `DIMALIGNED`, `DIMHORIZONTAL`, `DIMVERTICAL`, `DIMRADIUS`, `DIMDIAMETER`, `DIMANGULAR` or `DIMANGULAR3P`. For example, `CIRCLE Rim = O 65` draws a circle. Use `SELECT Rim` before a move or copy. Hidden objects cannot be selected and locked layers keep their usual protection.

Numbers and points can each be reassigned within their own type. Choose a fresh name for each drawn object. The name follows that object through edits and undo. Erasing it makes the reference unavailable until the object is restored. A previously calculated point keeps its coordinates even if the source moves. Drawing files save the resulting objects. Save the script to keep the names and construction steps.

### Construction reference

| Expression | Result |
| --- | --- |
| `X(P)`, `Y(P)`, `DISTANCE(A,B)` | A coordinate or the distance between two points. |
| `ANGLE(A,B)`, `ANGLE(A,O,B)` | Signed direction from A to B measured from positive X, or the smaller angle at O, in degrees. |
| `MIDPOINT(A,B)`, `MIDPOINT(edge)` | The midpoint of two points, a line or an arc. For a single Bézier span, this returns the point at parameter 0.5. |
| `START(edge)`, `END(edge)` | Endpoints of a line or arc, or the first and last stored points of a polyline, spline or Bézier curve. |
| `CENTER(curve)`, `RADIUS(curve)` | Center or radius of a circle or circular arc. `CENTER` also accepts an ellipse or elliptical arc. |
| `ROTATE(P,O,90)`, `OFFSET(P,dx,dy)` | Rotate P counterclockwise about O or shift its coordinates. |
| `LINE(A,B)`, `CIRCLE(O,r)`, `CIRCLE(O,A)` | An infinite helper line or a helper circle defined by radius or through point. These create no drawing objects. |
| `PROJECTION(P,edge)` | Foot of the perpendicular from P to the infinite line through the edge. |
| `PARALLEL(P,edge)`, `PERPENDICULAR(P,edge)` | A helper line through P. Add a third argument to get a point at that signed distance from P, along the edge direction or 90 degrees counterclockwise from it. |
| `INTERSECTION(first,second,LEFT)` | A common point of lines, circles, ellipses, arcs, splines or Bézier curves. Drawn lines stop at their endpoints and arcs stop at their sweep limits. `XAXIS` and `YAXIS` extend indefinitely. |
| `TANGENT(P,curve,TOP)` | Contact point of a tangent from point P to a circle, ellipse, arc, spline or Bézier curve. |

Omit the last argument of `INTERSECTION` or `TANGENT` for a single solution. When there are several, choose `LEFT` or `RIGHT` by X, or `BOTTOM` or `TOP` by Y. If the two points tie on an axis, choose the other axis. Missing or ambiguous solutions stop the command.

To keep the second circle invisible, replace the `CIRCLE C2` and `POINT P` lines above with `POINT P = INTERSECTION(CIRCLE(M,A),XAXIS,LEFT)`. The [15-step example](../samples/regular-pentagon.dfscript) uses helper circles to step the chord around the rim.

## Inspection and validation

Select one or more objects and enter `INSPECT`. The status bar shows a summary. Click **Report** beside **Script** to read or copy the full results. Each inspection in a script includes its line number. These commands preserve your selection, active tool and undo history.

Try this example in a blank drawing. It checks a square inscribed in a circle and measures its area in square drawing units.

```text
CIRCLE Rim = 0,0 5
PL Square = 5,0 0,5 -5,0 0,-5 CLOSE
INSPECT Square
CHECK CLOSED Square
CHECK EQUAL_LENGTH Square
CHECK ANGLES Square 90
CHECK ON_CIRCLE Square Rim
CHECK NO_DUPLICATES
VALIDATE
MEASURE AREA Square
```

### Object references and measurements

`#001` means the first object in the current drawing order, including hidden layers. Erasing objects can change these numbers. Use a [name](#named-geometry-and-construction-functions) to track an object through edits within a script. `INSPECT ALL` lists objects with their numbers, layer, geometry and unique IDs. `INSPECT LAST` reads the last object in drawing order. `SELECT #002` obeys the usual visibility rules.

| Input | Result |
| --- | --- |
| `INSPECT #001` | Read a single object, even on a hidden or locked layer. |
| `CALC CENTER(#001)` | Use a numbered object in a construction expression. |
| `MEASURE DISTANCE A P` | Distance between named points, coordinates or point expressions. |
| `MEASURE ANGLE A B`, `MEASURE ANGLE A O B` | Signed direction or the smaller angle at O, in degrees. |
| `MEASURE ANGLE #003` | Sweep of an angular dimension in degrees, including reflex angles. |
| `MEASURE LENGTH #002` | Total path length, circle circumference, ellipse perimeter, arc length or dimension length. Angular dimensions report arc length. |
| `MEASURE RADIUS Rim` | Radius of a circle, arc, radial dimension or angular dimension arc. |
| `MEASURE DIAMETER Rim` | Diameter of a circle, an arc's parent circle or a radial dimension. |
| `MEASURE AREA Square` | Area of a circle, ellipse, rectangle or simple closed polyline. |

### Checks that stop a script

A failed `CHECK` or `VALIDATE` stops execution at its line. The default **One undo step** mode discards all staged edits. Line-by-line mode keeps completed edits and supports **Resume**. The report records what each check saw at that line.

| Input | Requirement |
| --- | --- |
| `CHECK CLOSED Square` | A circle, ellipse, rectangle or polyline with at least three edges and matching first and last points. |
| `CHECK EQUAL_LENGTH Square` | All edges have equal lengths, including the closing edge. |
| `CHECK EQUAL_LENGTH EdgeA EdgeB` | Two or more objects have equal total lengths. |
| `CHECK ANGLES Square 90` | Every interior angle of a simple closed polygon matches the given angle. |
| `CHECK ON_CIRCLE Square Rim` | Every vertex of a line, rectangle or polyline lies on the given circle. |
| `CHECK NO_DUPLICATES` | The drawing has no duplicate objects. |
| `VALIDATE` | Check entity IDs, layer references, finite coordinates and the required geometry for each object type. Report entity, layer and invalid object counts. |

Use `CLOSE` to return exactly to the first vertex. For polylines, inspection, area, grips, hatching and path edits also recognize small arithmetic errors at the seam. The allowance depends on the shorter adjacent edge and the floating-point spacing of each coordinate. It never exceeds 0.001% of that edge per axis. The stored vertices stay unchanged during inspection and hatching.

Distance checks, searches, endpoint joins, corner edits, annotation links and typed split, trim and extend picks use the equivalent of `1e-8` mm in the drawing units. Angle checks use `1e-8` degrees. Straight segment length and on-circle checks also account for the resolution of the endpoint coordinates along the measured direction, capped at 0.01% of the length per segment.

Append `TOL` and a nonnegative absolute value or expression in drawing units (degrees for angle comparisons) to replace the automatic allowance, as in `CHECK EQUAL_LENGTH Square TOL 0.001`. `CHECK CLOSED Square TOL 0` requires exactly matching endpoints. A looser check does not change the path or its eligibility for editing.

### Finding geometry

`FIND` searches across all layers and succeeds even when it finds matches. Review the object numbers in **Report** before editing. A drawing with malformed geometry may need attention first. Use `VALIDATE` to locate the affected objects.

- `FIND DUPLICATES` compares geometry across layers. It recognizes reversed paths and closed paths with a different starting vertex. Straight paths must have matching vertices. Text comparisons include placement, content, height and rotation.
- `FIND OVERLAPS` finds pairs of objects sharing a positive length of straight edge or circular sweep, including duplicate paths. A crossing or a single shared endpoint is allowed.
- `FIND OPEN_ENDPOINTS` lists ends of lines, open polylines and arcs that do not touch another path. A contact with the middle of an edge counts as connected. Overlap and endpoint searches ignore text and dimensions.

Reports list up to 200 objects or findings per query and preview up to 32 coordinates per path. Script reports are limited to 65,536 characters. The [pentagon example](../samples/regular-pentagon.dfscript) checks all five sides, angles and vertex positions before the run commits.

## Drawing scripts

Paste these lines into the command bar in a blank drawing and press **Enter**. To type several lines yourself, use **Shift+Enter** between commands.

```text
# Two circles with the same radius
LAYER CREATE Compass COLOR #FFDA55
CIRCLE 0,0 R65
SELECT LAST
COPY @180,0
TEXT 90,75 "Radius 65" HEIGHT 10 ALIGN CENTER
```

For longer scripts, select **Script** beside the command bar. Paste into the editor or use **Open** to load a UTF-8 `.dfscript` file. Opening a file only displays the text. Review it and the target drawing, then choose **Run all** or press **Ctrl+Enter** in the editor. The editor uses plain **Enter** for new lines.

Toggle **Script** to hide the editor and keep your draft. Use **Save As** to save the script separately from your drawing. DatumForge prompts you about unsaved script text when you open another script or close the application.

Try [regular-pentagon.dfscript](../samples/regular-pentagon.dfscript) in a new millimeter drawing. Zoom out to see all 15 panels and read each row from left to right. Gray marks carry over from earlier steps. Yellow highlights the current construction and compass pivot. The final pentagon appears in cyan.

- **01–05** Draw the circle and diameter LB. Use equal arcs from L and B to locate X, then draw the perpendicular diameter through O and X to find A.
- **06–10** Bisect OB to find M. Swing an arc from A about M to meet OL at P.
- **11–15** Keep the compass set to AP. Mark C and F from A, then D from C and E from F. Connect A, C, D, E, F and A in order.

### Execution and errors

- Each line uses one [complete command](#complete-single-line-commands). Finish or cancel pending point or text entry first. Interactive instructions such as `LINE` followed by coordinates on other lines are rejected.
- Blank lines and lines beginning with `#`, `;` or `//` after indentation are ignored. Put comments on their own lines. Quoted text and hexadecimal colors keep their punctuation.
- Commands use the active drawing, selection and layout. Review edits such as `ERASE` before running a file.
- Execution stops at the first error. The line number counts blank lines and comments.

### One undo step

Multiline command-bar submissions always run as one transaction. The script editor has **One undo step** checked by default. If a line fails, the full script stays in the input with that line selected. Correct it and run the entire script again. The failed run leaves the drawing, selection and undo/redo history unchanged.

After a successful run, use the title bar's **Undo** or **Redo** once for the whole script. This includes geometry, layer creation and assignment, the current layer and drawing aids on the original layout. A run that changes only the selection or leaves the drawing and its settings unchanged keeps the existing history. Undo and redo clear the selection.

### Line-by-line mode

Clear **One undo step** in the script editor to keep completed edits when a later line fails. Each geometry edit has its usual undo step. Use **Resume at line…** after correcting an error to continue on the same drawing with the preceding lines unchanged. **Run all** starts at the beginning.

Scripts containing `UNDO`, `U` or `REDO` require line-by-line mode. These commands can change history from before the script started.

## Grid options and snapping aids

The **View** ribbon and status bar share the same drawing aids. Click **Snapping aids** to pause or resume grid snapping, object snapping and tracking together. Grid visibility stays independent. Click the arrow beside **Snapping aids** to edit the settings without changing whether the aids are active. While paused, changes made in the menu or with shortcuts take effect when you resume.

- Use **Grid options** on the ribbon to control grid visibility and spacing. On the status bar, click **Grid** to show or hide the grid and the number beside it to set the spacing in drawing units. Zoom in if the grid lines are too close together to display.
- Use the arrow beside **Snapping aids** to toggle **Grid snap** (default **F9**) and **Object snap** (default **F3**) independently. The two icons on the status bar show which are on. Grid snap uses the grid spacing even when the grid is hidden.
- Click any object snap row to toggle it. Each row uses the same gold marker as the cursor. Highlighted modes stay selected while object snapping is paused. You can change several modes without closing the menu.
- Find **Ortho** and **Polar** under **Tracking** in the snapping aids menu. Click the angle beside **Polar** to change the increment. The default is 45°.

For spacing and angle, choose a preset or type a value and press **Enter** or click **Apply**. Both decimal points and commas work. Spacing must be positive. Angles must be greater than 0° and at most 180°. Press **Esc** to discard unconfirmed input. Saving a project keeps these settings separately for each layout.

## Orthographic tracking

Press **F8**, choose **Ortho** under **Tracking**, or enter `ortho` to constrain pointer input to the dominant horizontal or vertical axis from the active tool's current reference point. Exact object snaps take precedence over orthographic tracking. Otherwise grid snapping is applied before the axis constraint. Typed coordinates remain exact and are not constrained.

## Polar tracking

Press **F10**, choose **Polar** under **Tracking**, or enter `polar` to constrain pointer input to the nearest multiple of the selected angle increment from the active tool's current reference point. Turning on Polar turns off Ortho and vice versa. Exact object snaps take precedence. Otherwise grid snapping is applied before the angle constraint. Typed coordinates remain exact.

## Object snaps

Use the arrow beside **Snapping aids** to choose individual object snap modes. Hidden layers are ignored. **Nearest** is off by default because it can capture any nearby visible edge. It acts as a fallback when no specialized snap is within range.

To pick crossings between straight segments, circles and arcs, turn on **Object snap** and select **Intersection**. Both settings are on in new layouts. Move close to the crossing you want and look for the gold **×** and **Intersection** label. If two snap types are equally close, the intersection wins.

For elliptical arcs, **Endpoint** finds the two ends and **Midpoint** finds the point halfway through the parameter sweep. Quadrants, intersections and tangent points are limited to the drawn portion.

For ellipses, **Intersection** works with straight segments, arcs, circles and other ellipses. **Quadrant** finds the four axis tips, even on rotated ellipses. **Perpendicular** finds the nearest point to the reference.

The cursor also recognizes tangent contacts and self-crossings of polylines. It uses the drawn extents of segments and arcs. Ordinary polyline corners remain endpoint snaps. Overlapping segments and coincident circles have no unique crossing to pick.

The gold marker matches the icon in the menu. Look for a square at endpoints, a diamond at midpoints, a circle at centers, a plus sign at quadrants and two horizontal bars for **Nearest**. A nearby object snap takes priority over grid snapping and tracking.

### Perpendicular and tangent

Turn on **Object snap** and select **Perpendicular** or **Tangent**. Both modes are off by default. Pick a starting point first. For a polyline, the last vertex becomes the reference for each new segment.

- **Perpendicular** shows a right-angle marker where the line from your reference meets a straight segment at 90°. The foot must be on the segment. On circles and arcs, move near either point where the line through the reference and the center crosses the curve. A reference at the center gives no unique direction.
- **Tangent** shows a circle touching a straight line. Start outside a circle, ellipse or arc and move near one of the two possible contact points. The closer contact wins. A reference inside or on the circle gives no tangent segment.

Only contacts on the drawn part of an arc are eligible. If a contact coincides with a midpoint or quadrant, the directional marker takes priority. Click to finish a line at the contact, or type a length to use that direction while keeping the entered length. The gold marker shows the contact and the green crosshair shows the resulting endpoint.

### Extension and parallel

In **Snapping aids**, turn on **Object snap** and enable **Extension**, **Parallel** or both. These modes are off by default. Move over an edge without clicking to use it as a reference. The edge turns gold and dashed lines show the available guides.

- **Extension** follows a line, polyline segment or rectangle edge beyond either end. Hover over the desired edge before passing a shared corner. For an arc, the guide follows the remaining part of its circle. You can place the first point of a new line on an extension.
- **Parallel** needs a starting point. Pick it first, hover over a straight edge, then move toward the dashed line through your starting point. Follow it in either direction. Look for two slanted strokes at the snap point.

Hover over a different edge to change the reference. Click to accept the projected point or type a length to use the indicated direction. Entering an angle overrides the guide. Point snaps such as endpoints and intersections take priority over a guide, which in turn takes priority over **Nearest** and the grid. Pick a fresh reference for each new point. Guides are temporary and leave the original geometry unchanged.

## Undo and redo

Each drawing has its own undo history for geometry, annotation, view and layer edits. A change to a source and its linked dimensions takes one step. Use **Ctrl+Z** to undo and **Ctrl+Y** or **Ctrl+Shift+Z** to redo while the viewport has focus. A new edit clears that drawing's redo stack.

Undo and Redo use the open drawing’s in-memory history. With [project history](file-formats.md#project-history) enabled, a project save also keeps previous revisions of existing project files. Standalone saves do not create these snapshots.
