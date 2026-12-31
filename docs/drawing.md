# Drawing geometry

[Editing guide](editing.md)

Choose a shape on **Insert** or enter a [drawing command](commands.md#draw). Use [snaps and tracking](precision.md#grid-options-and-snapping-aids) for precise placement. For mechanical features, see [holes](mechanical.md#holes) and [spur gears](mechanical.md#external-spur-gears).

## Lines, circles and rectangles

| Tool | Pick on the canvas | Command example |
| --- | --- | --- |
| Line | Pick the start and end, or aim from the start and [type a length](precision.md#type-a-radius-or-distance). | `LINE 0,0 80,0` |
| Circle | Pick the center, then a point on the rim or type the radius. | `CIRCLE 40,20 10` |
| Rectangle | Pick opposite corners or [type the width and height](precision.md#type-a-rectangles-width-and-height) after the first corner. | `RECT 0,0 80x40` |

## Arcs and polylines

On the **Insert** ribbon, use the arrow beside **Arc** to choose a point order and start drawing. DatumForge remembers your choice for the **Arc** button, keyboard shortcut, and `arc` command.

- **Start → End → Mid** (default) fixes both endpoints first. Move the pointer to bend the arc, then pick a point on the curve.
- **Start → Mid → End** fixes the start and a point on the curve first. Move the pointer to place the end.

**Mid** can be anywhere along the curve. Click or enter coordinates for each point. Relative coordinates use the last accepted point. After the second pick, the preview shows the radius and signed sweep. Switching the order keeps your picks and changes how the second point is used. If a point repeats an earlier pick or all three points lie on one line, choose another point to continue.

The **Polyline** tool keeps accepting vertices and previews both its committed segments and the pending segment. Press **Enter**, double-click the final vertex, or right-click to finish the polyline. Press **Escape** to discard the unfinished polyline. A polyline requires at least two distinct vertices.

**Backspace** removes the last vertex and moves the starting point for the next segment back one step. If you're entering a distance, Backspace edits the number first. After three distinct vertices, press **Ctrl+Enter** to connect back to the first vertex and finish. Both shortcuts work on the canvas and in an empty command bar. You can also type `BACK` or `CLOSE` during interactive polyline construction. The finished polyline takes one Undo step.

## Polygon

Choose **Insert → Polygon** or enter `POL`. Set **Sides** beside the command field. The default is six and the range is 3 to 1024.

| Mode | Pick two points | Example |
| --- | --- | --- |
| Inscribed (default) | Center, then a vertex | `POL 6 0,0 40` places all six corners 40 units from the origin. |
| Circumscribed | Center, then a side midpoint | `POL 4 CIRCUMSCRIBED 0,0 20` draws a square 40 units across. |
| Edge | Start, then end of the first side | `POL 5 EDGE 0,0 30,0` draws a pentagon above the edge. Reverse the picks to draw below it. |

After the first pick, aim and type a radius or edge length. Press **Tab** to set the angle in degrees, then **Enter** to finish. You can also change the side count while previewing the shape.

The result is one closed polyline. Dragging a vertex edits that corner independently. Use **Explode** to turn the sides into separate lines.

## Ellipse

Choose **Insert → Ellipse** or enter `EL`. Pick the center, then the tip of the first axis. Move the pointer to preview the ellipse and click to set the second radius. Only the perpendicular distance from the first axis counts. Either radius can be longer.

For exact dimensions, enter `ELLIPSE 0,0 40 20 30`. This draws an 80 by 40 ellipse centered at the origin and rotated 30° counterclockwise. Omit the angle for a horizontal first axis. You can also use three points, such as `EL 0,0 40,0 10,20`.

Drag the center grip to move the ellipse or an axis grip to resize it. **Properties** shows both radii, rotation, perimeter and area.

## Elliptical arc

Choose **Insert → Elliptical arc** or type `EA`. Pick the center, the first axis tip and the perpendicular extent, just as for an ellipse. Pick a start direction and an end direction. The green preview follows the ellipse counterclockwise between the two picks. To go clockwise, type a negative sweep instead of picking the end.

For an upper half ellipse, enter `EA 0,0 40 20 0 180`. Change `180` to `-180` for the lower half. Append `30` to rotate the entire shape by 30°.

The full syntax is `ELLIPTICALARC center radiusX radiusY start sweep [rotation]`. Start and sweep are parameters in degrees. Imagine marking the angles on a circle before stretching it into the ellipse. The first axis tip is 0° and the perpendicular tip is 90°. At 45° the point is about 70.7% of the way along each radius. The sweep must be nonzero and smaller than 360° in magnitude.

Drag the center grip to move the arc or either endpoint grip to change its span. Use **Properties** to resize either radius, rotate the axes, edit the start and sweep, or read the arc length.

## Bézier

Choose **Insert → Bézier** or type `BZ`. Pick the start point, the first handle, the second handle and the endpoint. The fourth pick finishes the curve. Press **Backspace** or type `BACK` to remove the last pick. **Escape** cancels.

Try `BZ 0,0 0,40 60,40 60,0`. The curve starts at the origin, reaches its highest point at `30,30` and ends at `60,0`. The two handles at height 40 control how the curve leaves the start and approaches the end. Use [Spline](#spline) when the curve should pass through every point you pick.

Select the curve to see its square anchors, round handles and dashed guide lines. Drag a handle to change its direction or reach. Drag an anchor to carry the attached handles with it. For precise edits, use Properties or a command such as `SET V2Y 50`.

Pick the starting point again as the endpoint to make a loop. Use **Join** to connect open Bézier curves into a longer editable path. **Endpoint** snaps to anchors and **Midpoint** snaps halfway through each span's parameter range. The handles are available as grips when selected.

## Spline

Choose **Insert → Spline** or type `SP`. Pick at least three distinct fit points. The preview passes through your picks and updates as you move the pointer. To enter a distance, use the straight-line distance from the last fit point.

- **Enter**, right-click or double-click the final point to finish.
- **Ctrl+Enter** or `CLOSE` joins the ends with a smooth curve. Picking the first point again and finishing also closes it.
- **Backspace** or `BACK` removes the last point. **Escape** discards the unfinished curve.

Try `SP 0,0 20,30 50,10 80,20`. Select the spline and drag a grip to reshape the nearby spans, or edit the point coordinates in Properties. Length follows the curve. Closed splines also report area.

**Endpoint** snaps to fit points. **Midpoint** snaps halfway through each span's cubic parameter. **Nearest**, **Tangent** and **Perpendicular** follow the curve. **Intersection** works with straight edges, circles, ellipses, arcs, splines and Bézier curves.
