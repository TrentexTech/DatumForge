# Precision input and snapping

[Editing guide](editing.md)

Use the pointer to choose a direction, type a size on the canvas or snap to geometry. To specify a point with coordinates, use the [command bar](commands.md#command-and-coordinate-entry).

## Cursor and live measurements

When selecting objects, aim with the white dot at the center of the crosshair. The gaps around it keep nearby geometry visible. The cursor stays the same size as you zoom. The arms and symbol change without moving the click point.

| Selection cursor | Meaning |
|---|---|
| White | No selectable object under the pointer |
| Mint | The pointer is over an eligible object |
| Cyan with a gold badge | The pointer is over an [editable grip](selection.md#interactive-grips) |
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

## Grid options and snapping aids

The **View** ribbon and status bar share the same drawing aids. Click **Snapping aids** to pause or resume grid snapping, object snapping and tracking together. Grid visibility stays independent. Click the arrow beside **Snapping aids** to edit the settings without changing whether the aids are active. While paused, changes made in the menu or with shortcuts take effect when you resume.

- Use **Grid options** on the ribbon to control grid visibility and spacing. On the status bar, click **Grid** to show or hide the grid and the number beside it to set the spacing in drawing units. Zoom in if the grid lines are too close together to display.
- Use the arrow beside **Snapping aids** to toggle **Grid snap** (default **F9**) and **Object snap** (default **F3**) independently. The two icons on the status bar show which are on. Grid snap uses the grid spacing even when the grid is hidden.
- Click any object snap row to toggle it. Each row uses the same gold marker as the cursor. Highlighted modes stay selected while object snapping is paused. You can change several modes without closing the menu.
- Find **Ortho** and **Polar** under **Tracking** in the snapping aids menu. Click the angle beside **Polar** to change the increment. The default is 45°.

For spacing and angle, choose a preset or type a value and press **Enter** or click **Apply**. Both decimal points and commas work. Spacing must be positive. Angles must be greater than 0° and at most 180°. Press **Esc** to discard unconfirmed input. Saving a project keeps these settings separately for each layout.

### Rounding

Object snaps take priority over grid snapping. Grid and polar steps, `ROUND()`, coordinate readouts and dimension labels round halfway values to the nearest even result. For example, 2.5 steps becomes 2 and 3.5 becomes 4. Labels round the shortest decimal representation of the measurement, so 2.675 at two places reads 2.68. Presentation rounding leaves the geometry unchanged.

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
