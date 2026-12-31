# Command bar reference

[Editing guide](editing.md)

Use one command at a time for interactive work. Paste several complete commands together to [run a script](scripts.md#drawing-scripts). The [mechanical drafting guide](mechanical.md) covers the `DRAFT` commands.

## Command and coordinate entry

The command bar below the viewport accepts tool names, distances, angles, and precise points. Press **Enter** to submit an entry.

Press **Ctrl+L** to move between the canvas and the command bar. You can change this shortcut in Settings. Use **Up** and **Down** or the history button beside **Enter** to recall and edit a previous entry. Press **Down** past the most recent entry to restore your draft. Each open drawing keeps up to 20 distinct successful single-line entries in memory. Multiline scripts and literal labels entered after placing a text point stay out of history.

At the end of a command prefix, **Tab** completes a unique match. For example, type `DRA`, press **Tab**, type `AXI` and press **Tab** to see the axial section arguments. The command bar also offers selection filters and object types. Combine filters with `SELECT TYPE Circle LAYER "Outer rims"`. Hidden objects are excluded, and a failed search keeps the current selection.

With **Select** active and the command bar empty, press **Space** on the canvas to restart the last interactive tool with the current selection. Switching drawings clears the repeat shortcut's memory. Space skips Erase, Join, Explode and complete command lines. During target selection it still confirms your picks.

- Use `100,50` for an absolute Cartesian point.
- Use `@25,-10` for a relative Cartesian point.
- Use `@50<30` to move 50 units at 30° from the reference point.

Relative points use the active tool's current reference point as their origin—the previous vertex while drawing a polyline. Typed coordinates are exact and therefore do not pass through grid or object snapping.

While the Text tool is waiting for content, the command bar accepts the entry literally instead of interpreting it as a command or coordinate.

For a polyline, submit each vertex as a coordinate and then submit an empty command line to finish it.

### Common commands and aliases

| Task | Commands and aliases |
| --- | --- |
| Select and draw | `SELECT` (`SEL`), `LINE` (`L`), `POLYLINE` (`PL`), `POLYGON` (`POL`), `RECTANGLE` (`RECT`, `REC`) |
| [Draw curves](drawing.md) | `CIRCLE` (`C`), `ARC` (`A`), `ELLIPSE` (`EL`), `ELLIPTICALARC` (`EA`, `ELLIPTICARC`), `SPLINE` (`SP`), `BEZIER` (`BZ`, `BÉZIER`) |
| [Annotate](annotations.md) | `TEXT` (`T`), `LEADER`, `CENTERMARK`, `CENTERLINE` |
| Dimension | `DIMENSION` (`DIM`, `DIMALIGNED`, `DAL`), `DIMHORIZONTAL` (`DHO`), `DIMVERTICAL` (`DVE`), `DIMRADIUS` (`DRA`), `DIMDIAMETER` (`DDI`), `DIMANGULAR` (`DAN`), `DIMANGULAR3P` (`DAN3`) |
| [Transform](modify.md) | `MOVE` (`M`), `COPY` (`CO`), `ROTATE` (`RO`), `SCALE` (`SC`), `MIRROR` (`MI`), `STRETCH` (`S`, `STR`), `ARRAY` (`AR`) |
| [Edit paths](paths.md) | `SPLIT` (`SPL`), `TRIM` (`TR`), `EXTEND` (`EX`), `OFFSET` (`O`), `FILLET` (`F`), `CHAMFER` (`CHA`), `JOIN` (`J`), `EXPLODE` (`X`) |
| Erase and restore | `ERASE` (`E`, `DELETE`), `UNDO` (`U`), `REDO` |
| [Drawing aids](precision.md#grid-options-and-snapping-aids) | `GRID`, `ORTHO`, `POLAR`, `SNAP`, `OSNAP` |

Type aliases in the command bar. On the canvas, the same key can have a different [shortcut](user-data.md). For example, `F` starts Fillet in the command bar and frames the selection on the canvas by default.

## Complete single-line commands

Type a complete command in the command bar and press **Enter** once. For example, `CIRCLE 0,0 R65` draws a circle immediately. Entering `CIRCLE` alone still starts interactive picking. Command names, aliases and option keywords ignore case.

Enter one command per line. Use a decimal point for fractions, a comma between coordinates and spaces between arguments. Start with an absolute point. Subsequent points can use `@dx,dy` or `@distance<degrees` relative to the preceding point. Complete commands ignore the pointer and snapping. A rejected line stays available for correction and preserves an unfinished construction. A successful construction or transform returns to Select.

### Draw

| Example | Result |
| --- | --- |
| `LINE -65,0 65,0` | Draw a horizontal diameter. |
| `L 5,0 30<90` | Draw a 30-unit line pointing up. |
| `POLYGON 6 0,0 40 30` | Draw a regular hexagon with its first vertex 40 units from the origin at 30°. See [Polygon](drawing.md#polygon) for the other modes. |
| `EA 0,0 40 20 0 -90 30` | Draw a clockwise quarter of an ellipse rotated 30°. |
| `ELLIPSE 0,0 40 20 30` | Supply center, first radius, second radius and optional angle in degrees. |
| `CIRCLE 0,0 R65` | Supply a radius as `R65`, `65`, `RADIUS 65` or a point such as `0,65`. |
| `RECT 10,20 80x40` | Extend right and up. Use `RECT 10,20 @-80,40` for another quadrant. |
| `BZ 0,0 0,40 60,40 60,0` | Draw a [Bézier curve](drawing.md#bézier) using a start point, two handles and an endpoint. |
| `SP 0,0 40,0 20,30 CLOSE` | Draw a [spline](drawing.md#spline) through three points and close it smoothly. |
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

Select objects on the canvas or enter `SELECT ALL`, `SELECT LAST`, `SELECT NONE` or `SELECT name` for a [named object](scripts.md#named-geometry-and-construction-functions). Combine references with spaces, as in `SELECT #018 #019` or `SELECT Pilot #019`. Repeated references count once. Invalid or hidden references leave the selection unchanged. Locked objects can be selected for inspection and stay protected from edits. Each completed geometry edit takes one undo step.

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
