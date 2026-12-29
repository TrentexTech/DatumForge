# Mechanical drafting

Select the source objects, then open **Annotate → Mechanical** to adjust the preview and apply, or use a single command. Distances use drawing units. Each operation is one undo step. Geometry remains editable and exports through the normal drawing pipeline.

## Orthographic views

- `DRAFT PROJECT Down 20 50` starts projected edges 20 below the selection, extending 50 farther. Directions are Up, Down, Left and Right.
- `DRAFT GUIDES Right 0 100` creates snap targets on a dotted, non-printing Construction layer. Hide the layer to clear the view.

Use original linework, rectangle corners, polyline vertices, three-point arc points or circles. Circles project the centerline and both extremes. Coincident stations use the first source. Draw the cross edges and decide which edges are hidden yourself.

Source moves, transforms and property edits update the shared coordinate, leaving the view depth fixed. Direct geometry edits and copies of projected edges detach them. Locked targets, erased sources and topology changes leave the last geometry in place.
