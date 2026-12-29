# Mechanical drafting

Select the source objects, then open **Annotate → Mechanical** to adjust the preview and apply, or use a single command. Distances use drawing units. Each operation is one undo step. Geometry remains editable and exports through the normal drawing pipeline.

## Orthographic views

- `DRAFT PROJECT Down 20 50` starts projected edges 20 below the selection, extending 50 farther. Directions are Up, Down, Left and Right.
- `DRAFT GUIDES Right 0 100` creates snap targets on a dotted, non-printing Construction layer. Hide the layer to clear the view.

Use original linework, rectangle corners, polyline vertices, three-point arc points or circles. Circles project the centerline and both extremes. Coincident stations use the first source. Draw the cross edges and decide which edges are hidden yourself.

Source moves, transforms and property edits update the shared coordinate, leaving the view depth fixed. Moving a whole view preserves matching links. Direct geometry edits and copies of projected edges detach them. Locked targets and erased sources leave the last geometry in place. Operations that replace a path, including split and trim, detach its references. Undo restores them.

## Hatching and plate sections

- `DRAFT HATCH 3 45` clips lines spaced 3 apart at 45° to selected rectangles, closed polylines and circles. Nested loops alternate material and void. Join loose segments before hatching.
- `DRAFT SECTION Mid 20 25 3 A` cuts horizontally at mid-height (or enter a Y coordinate). A 20-thick section appears 25 below the selection with hatch spacing 3, cutting arrows and a section label. Select the outline and through cuts only. This assumes a uniform extrusion, so omit stepped recesses, blind holes and thread symbols. Both tools produce static linework.

## Machining details

Select equal pilot circles. The following commands add rims, center marks and one counted leader. Use Left or Right for the leader side.

- `DRAFT COUNTERBORE 14 6 Right` specifies outer diameter and recess depth.
- `DRAFT COUNTERSINK 16 90 Left` specifies outer diameter and included angle in degrees.
- `DRAFT TAP 10 1.5 Right` draws a three-quarter thread arc for a through thread. Both nominal diameter and pitch are in millimeters, even in an inch drawing.

Select a single line for `DRAFT DATUM A Left` or `DRAFT FINISH 3.2 Left`. Side follows the line from start to end. Surface roughness is Ra in µm. Symbols and notes are static drafting aids. Check dimensions, thread sizes and machining requirements against your part specification.

## Dimensions and leader placement

- Select linear dimensions **and** the measured geometry, then `DRAFT LINK`. Endpoints must match vertices, centers or circle quadrants. For a radius or diameter select the matching circle. Ambiguous selections are rejected. Use `DRAFT UNLINK` to freeze measurements. Links are native drawing data. They follow the same editing rules as projected edges.
- Select dimensions and use `DRAFT TOLERANCE ±0.02`, `DRAFT TOLERANCE H7` or `DRAFT TOLERANCE Clear`. This replaces any label override. In custom dimension labels `<>` means the current measurement. Units follow the suffix.
- `DRAFT SPACE Positive 10` places parallel dimensions above or right of the reference points, sharing rows for adjacent spans. Negative uses below or left. Leader landings align separately on each side, spaced around their original mean height.

At low zoom, the viewport tries nearby rows for overlapping leader and dimension labels, drawing a connector to a displaced label. This affects picking and display only. Use Space annotations to change the drawing and exported positions.

## Isometric tracking

In **Snapping aids → Tracking**, choose an isometric plane to enable Ortho for that plane. Top uses the two 30° slopes. Left and Right use vertical and one slope. Object snaps still take priority. Switch back to horizontal and vertical for regular Ortho.

## Pictorial views

`DRAFT ISO Top 150 0 20` projects a copy around the selection center, shifts it by X and Y, and adds 20 of depth. Choose Top, Left, Right or Cabinet (half-depth at 45°). Use zero depth for a flat face. Circles and arcs project to editable ellipses and elliptical arcs.

Depth works on a single circular or elliptical face, or one rectangle with detail on its front face. Only the outside extrusion edges are generated. Interior details stay on the face. The view is a static 2D copy.

## Sheet templates

`DRAFT SHEET A3 Auto BH-160 "Bearing housing" "6061-T6" A` creates an editable landscape sheet and title block around visible printable geometry. Choose A4, A3 or Letter. Auto chooses a whole-number scale denominator of at least one. Supply a denominator instead of Auto to set the scale. The drawing stays at model size. Check label clearance in the preview and use the indicated scale when printing.
