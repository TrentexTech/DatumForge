# Editing paths and corners

[Editing guide](editing.md)

Choose a [Modify tool](modify.md#modify-tools) before or after selecting the geometry. The table shows which operations preserve a curve and which convert it to straight segments.

## Edit compatibility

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

## Split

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

## Trim

Select one line, circular or elliptical arc, polyline, Bézier curve, rectangle, ellipse or circle on an editable layer. Choose **Modify → Trim** or enter `TRIM` (`TR`). Move over the portion to remove. Red shows what will be removed and green shows what will remain. Click to apply or press **Esc** to return to Select. You can assign a shortcut in Settings.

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

## Extend

Select one line, circular or elliptical arc, or open polyline on an editable layer. Choose **Modify → Extend** or enter `EXTEND` (`EX`). Hover over the half of the path you want to lengthen. The green preview shows the added portion and a ring marks the new endpoint. Click to apply or press **Esc** to cancel. You can assign a shortcut in Settings.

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

## Offset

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

## Fillet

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

## Chamfer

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

## Join and Explode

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
