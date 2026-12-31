# Drawing scripts and validation

[Editing guide](editing.md)

Use the same [commands](commands.md#complete-single-line-commands) as the command bar. Start each example in a blank drawing. Jump to [expressions](#variables-and-expressions), [named geometry](#named-geometry-and-construction-functions) or [validation](#inspection-and-validation). To use scripts from a connected client, see [local MCP access](mcp.md#example-construction).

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

- Each line uses one [complete command](commands.md#complete-single-line-commands). Finish or cancel pending point or text entry first. Interactive instructions such as `LINE` followed by coordinates on other lines are rejected.
- Blank lines and lines beginning with `#`, `;` or `//` after indentation are ignored. Put comments on their own lines. Quoted text and hexadecimal colors keep their punctuation.
- Commands use the active drawing, selection and layout. Review edits such as `ERASE` before running a file.
- Execution stops at the first error. The line number counts blank lines and comments.

### One undo step

Multiline command-bar submissions always run as one transaction. The script editor has **One undo step** checked by default. If a line fails, the full script stays in the input with that line selected. Correct it and run the entire script again. The failed run leaves the drawing, selection and undo/redo history unchanged.

After a successful run, use the title bar's **Undo** or **Redo** once for the whole script. This includes geometry, layer creation and assignment, the current layer and drawing aids on the original layout. A run that changes only the selection or leaves the drawing and its settings unchanged keeps the existing history. Undo and redo clear the selection.

### Line-by-line mode

Clear **One undo step** in the script editor to keep completed edits when a later line fails. Each geometry edit has its usual undo step. Use **Resume at line…** after correcting an error to continue on the same drawing with the preceding lines unchanged. **Run all** starts at the beginning.

Scripts containing `UNDO`, `U` or `REDO` require line-by-line mode. These commands can change history from before the script started.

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
