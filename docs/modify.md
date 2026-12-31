# Moving, reshaping and repeating objects

[Editing guide](editing.md)

Use **Modify** to work on a [selection](selection.md#selection). For cutting, extending or combining paths, check [which tools support each object](paths.md#edit-compatibility).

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

The selection stage skips hidden, locked and unsupported objects. Use [quick selection](selection.md#quick-selection), `SELECT #001` or `SELECT name` to replace the pending selection. For a transform, Join, Explode or Erase, submit an empty line to confirm. Scripts require complete commands with targets selected in advance or specified on the command line.

For precise placement, use [object snaps and tracking](precision.md#grid-options-and-snapping-aids). The preview shows what each tool will change.

- **Move** shows the original in dimmed blue and the [new position](#move-and-copy) in green.
- **Copy** keeps the original bright blue and shows the [proposed copy](#move-and-copy) in green. Copies retain geometry and layer ownership but receive new entity IDs.
- **Rotate** uses the center of the editable selection. Click the arrow beside it for [Rotate around point](#rotate-around-point).
- **Scale** uses the center of the editable selection. Click a reference point away from the center, then move the pointer to preview the new size. Click to apply or press **Esc** to cancel. To hold a different point fixed, click the arrow beside **Scale** and choose [Scale around point](#scale-around-point).
- **Mirror** shows a live reflection across a [two-point axis](#mirror). Click once to start the axis and again to apply the reflection.
- **Stretch** [moves selected vertices together](#stretch) while the other vertices stay fixed.
- **Array** [repeats the selection along a line, in a grid or around a center](#array).
- **Split** divides [one selected object](paths.md#split) into two pieces.
- **Trim** removes [the picked portion](paths.md#trim) up to the nearest intersections.
- **Extend** lengthens [one end of an open path](paths.md#extend) to the next boundary.
- **Offset** creates a [parallel or concentric copy](paths.md#offset) on the same layer.
- **Fillet** [rounds a corner with a tangent arc](paths.md#fillet).
- **Chamfer** [cuts a straight bevel across a corner](paths.md#chamfer).
- **Join** [combines connected paths into a polyline, arc or circle](paths.md#join-and-explode).
- **Explode** [separates paths into lines and circles into arcs](paths.md#join-and-explode).
- **Erase** removes the selection immediately if you select first. **Delete** also erases an existing selection.

Degenerate operations, such as a zero-distance move or a rotation reference at the pivot, do not create journal entries.

Before the first click, the viewport marks the resolved insertion or reference point beneath the pointer and extends horizontal and vertical alignment guides across the viewport. After that point is set, a dimmer guide pair stays anchored to the first point while a brighter pair follows the moving preview point. Line-like tools and most transforms show a reference-to-target guide. Rotate and Scale show both the reference and the target from the pivot, rectangles show their pending bounds, and circles show their pending radius. Both preview stages use the same object-snap, grid-snap, and orthographic result that the next click will commit.

## Move and Copy

1. Select one or more objects and choose **Modify → Move** or **Modify → Copy**.
2. Click a base point. A gold bullseye marks it. To place a particular corner precisely, snap to that corner.
3. Move the pointer to preview the destination in green. The gold arrow runs from the base point toward the target. **ΔX** and **ΔY** show how far the objects will shift horizontally and vertically.
4. Click to apply, or aim in the desired direction, type a distance and press **Enter**. Use **Tab** to enter an exact angle.

Press **Esc** to cancel the preview. If you have typed a measurement, the first **Esc** clears it. One **Undo** restores the moved objects or removes the new copies.

## Rotate around point

1. Select one or more objects. On **Modify**, click the arrow beside **Rotate** and choose **Rotate around point**.
2. Click the point that should stay fixed. You can snap to a corner, use geometry on another object, or pick an empty spot. A gold bullseye marks this pivot.
3. Click a different point to set the starting direction. To turn a rectangle around its bottom-left corner, use that corner as the pivot and the bottom-right corner as the reference.
4. Move the pointer directly above the pivot to preview a 90° counterclockwise turn. The dashed gold line shows the starting direction, the green line follows the target, and the curved arrow shows the turn. The original stays dimmed in blue while the green outline previews the result.
5. Click to apply, or type a signed angle in degrees and press **Enter**. Negative angles turn clockwise.

Press **Esc** to pick a new pivot. If you have typed an angle, the first **Esc** clears it. One **Undo** reverses the whole rotation. The main **Rotate** button always uses the selection center and starts at step 3.

## Scale around point

1. Select one or more objects. On **Modify**, click the arrow beside **Scale** and choose **Scale around point**.
2. Click the point that should stay fixed. You can snap to a corner or another object's endpoint, or click in empty space. A gold bullseye marks this pivot.
3. Click a different point to set the reference distance. For example, to keep a rectangle's bottom-left corner fixed, pick it as the pivot and use the bottom-right corner as the reference.
4. Move the pointer to preview the result in green over the dimmed blue original. The gold arrow shows where the reference point moves. Only distance from the pivot matters. Move halfway back to the pivot for **0.5×** or twice as far away for **2×**.
5. Click to apply, or type a positive factor such as `0.5` or `2` and press **Enter**.

Press **Esc** to pick a new pivot. If you have typed a factor, the first **Esc** clears it. One **Undo** restores the whole selection. The main **Scale** button always uses the selection center.

## Mirror

1. Select one or more objects and choose **Modify → Mirror**.
2. Click the first point on the reflection axis. A gold bullseye marks this fixed point.
3. Move the pointer to aim the axis. The solid gold line joins the two points and the dashed ends show how the axis extends across the drawing. The readout shows the distance and angle between the points.
4. Check the green reflection against the dimmed blue original. A gold arrow shows where the selection center moves. For a left-to-right flip, aim straight up or down from the first point.
5. Click the second point to apply the reflection. The selected objects move to the green positions. Circles keep their radius. Press **Esc** before the second click to cancel the preview or **Undo** after it to restore the original.

## Stretch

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

## Array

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
