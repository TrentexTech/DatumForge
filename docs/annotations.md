# Dimensions, leaders and text

[Editing guide](editing.md)

Use **Annotate** to mark centers, label features and place measurements. See [mechanical drafting](mechanical.md#dimensions-and-leader-placement) for tolerances, spacing and repairing links to source geometry.

## Center marks and centerlines

Select circles or arcs and choose **Annotate → Mark** to add crosses in one undo step. **Centerline** connects two circular centers or bisects two parallel lines. The annotations use the current layer and stay independent of the source geometry. Without a selection, pick a center and one arm tip for a mark, or two endpoints for a centerline. Try `CENTERMARK 0,0 8,0` and `CENTERLINE -50,0 50,0`. Drag a mark's center to move the cross or its tip to resize and rotate it.

## Leaders and hole callouts

Choose **Annotate → Leader**, pick the arrow tip and the bend, then type a note and press **Enter**. Or enter `LEADER 0,0 30,15 "Finish edge"`.

To label holes, select one or more equal circles first, choose **Leader** and pick the landing outside the nearest circle. The same selection accepts `LEADER 30,15`.

The arrow follows the linked rim while the landing stays in place. Resizing all the holes together updates the diameter. If a hole is erased or the diameters diverge, the callout detaches and keeps its last measurement. To override a callout, select the leader and edit its properties or enter `SET COUNT 6` or `SET DIAMETER 5`. Changing the diameter manually can detach the callout. See [linking and repairing leaders](mechanical.md#dimensions-and-leader-placement).

## Dimension style and lettering

Use **Annotate → Style** to change existing and future dimensions in this drawing. **Classic** keeps open arrows and units. **Technical** uses filled arrows, hides length units and centers linear measurements in the line when they fit. Choose **Auto** or a fixed precision from zero to twelve decimal places. Undo and Redo include style changes. SVG export uses the drawing style, and opening the SVG as a new drawing restores it. Import into an existing drawing follows its style.

Auto normally shows up to three decimal places. Below 0.1 it keeps up to three significant digits, switching to scientific notation when those would need more than twelve places. Fixed precision retains trailing zeros. If a nonzero measurement would read as zero, the label falls back to Auto, so a 0.4 mm feature in a meter drawing reads `0.0004 m` even at three fixed places. Use Properties or `MEASURE` for the full value.

DatumForge uses the drawing's lettering family for text, dimensions and leaders. Older drawings and missing families use the bundled osifont, with Inter as fallback. Single-line text with a stored width keeps that width when opened, so lettering measured with an earlier font may appear slightly stretched or compressed.

**Label height** in **Annotate → Style** controls both dimension and leader lettering. The default is 3.5 mm. Labels scale with zoom like regular text. In a drawing that uses meters, the default label reaches a font size of 35 pixels at maximum zoom (1,000,000%). The viewport hides text smaller than 0.5 pixels and caps the font size at 2,048 pixels. SVG uses the specified physical height. The viewport and SVG use natural character widths, so a viewer that substitutes a different font may show slightly wider or narrower labels.

Labels stay anchored when you zoom or pan, even when they overlap. Dimension text sits 1.5 mm clear of the line or arc. Inline text has 1 mm of space on each side. Leaders and external radial dimensions use a 3 mm horizontal extension. Leader text starts 1 mm beyond that extension. The viewport uses 1 mm of padding around labels for the background and selection.

Hover over or click any part of a leader, including the arrowhead and horizontal extension, to highlight or select the annotation. This also works for hole callouts and radius and diameter dimensions. For linear and angular dimensions, you can pick the dimension line or arc, either arrowhead, and the full length of either extension line.

Dimension and leader arrowheads scale with zoom from a physical length of 2.5 mm, matching SVG export. On short spans, arrowheads shrink to at most one third of the dimension line or arc length, or half the distance from a leader's tip to its bend.

Linear extension lines leave a 1 mm gap at the measured point and extend 1.5 mm beyond the dimension line. When the point is 2 mm or less from the dimension line, a short mark extends 1.5 mm on each side instead. Angular dimension arms extend 1.5 mm past the reference point or the arc, whichever is farther from the vertex. These distances scale with zoom and match SVG export.

## Linear dimensions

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

Click a dimension label, dimension line or extension line to select it. Edit **Offset** in Properties or use `SET OFFSET -15` to reposition it. When both points match unique features in the same view or on the ungrouped drawing, the dimension follows those features. Check **Linked** in Properties. Use [Link dimensions](mechanical.md#dimensions-and-leader-placement) to choose between overlapping sources. Rotate and Mirror transform the measurement axis along with the points.

## Radius and diameter dimensions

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

## Angular dimensions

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

## Text

Choose **Annotate → Text** and pick an insertion point. Type in the editor beside the point to preview the lettering. The two **Align** lists place the point horizontally (Left, Center, Right) and vertically (Bottom, Middle, Top) within the text box. Set **Height** in drawing units. You can change all three settings while previewing.

To center a label inside a display opening, choose **Center** and **Middle**, snap to the rectangle center and type the label. For a legend above a switch, choose **Center** and **Bottom** and pick the gap above the switch.

For existing labels, select one or more text objects and choose **Properties → Alignment**. Each label previews around its own insertion point. Choose **Apply** to commit or **Cancel** to revert. To center an older label in an opening, apply **Middle Center**, then drag its grip to the opening's center.

For both text and leader notes, click another location to reposition the draft. **Place** or **Enter** creates the annotation. **×** or **Esc** discards it. The command field shares the draft. A command name such as `line` remains literal text. Placed text supports selection, transformations, undo and redo.
