# Roadmap

## Foundation — current

- project/drawing formats, history, layouts, layers, workspace shell
- per-user settings, window state, and recent projects/drawings — complete
- layout-specific viewport modules with resizing, reordering, removal, and restoration — complete
- basic viewport rendering and primitive creation
- live primitive and transform-guide previews — complete
- [Viewport navigation](editing.md#view-navigation) with zoom to fit, selection and window, per-layout view history and full screen — complete
- cross-platform build and test automation

## Editing core

- single and additive selection, [interactive grips](editing.md#interactive-grips), locked-layer-aware erase — complete
- [Quick selection](editing.md#quick-selection) by type, layer and editability, with inversion and previous selection recall — complete
- [Tool-first selection](editing.md#modify-tools) for transforms, Stretch, Array, Split, Trim, Extend, Offset, Fillet, Chamfer, Join, Explode and Erase — complete
- undo/redo transaction journal for create and erase operations — complete
- move/copy/rotate/scale with two-point viewport input and undo/redo — complete
- [Stretch](editing.md#stretch) vertices and shared endpoints with crossing selection, a live preview and undo/redo — complete
- [Array](editing.md#array) for linear, rectangular and circular patterns with live preview and undo/redo — complete
- [Split](editing.md#split) for open and closed geometry with two-piece previews and undo/redo — complete
- [Trim](editing.md#trim) to visible intersections or specified cutters, with a live preview and undo/redo — complete
- [Extend](editing.md#extend) lines, arcs and open polylines to visible or specified boundaries, with a live preview and undo/redo — complete
- [Offset](editing.md#offset) lines, polylines, rectangles, circles, arcs and ellipses with a live preview and undo/redo — complete
- [Fillet](editing.md#fillet) a rectangle or polyline corner or join two lines with a tangent arc, live preview and undo/redo — complete
- [Chamfer](editing.md#chamfer) a rectangle, polyline or pair of lines with one or two distances, live preview and undo/redo — complete
- [Join and Explode](editing.md#join-and-explode) for straight and curved paths with undo/redo — complete
- [Polygon](editing.md#polygon) with inscribed, circumscribed and edge construction, live previews and editable vertices — complete
- [Bézier curves](editing.md#bézier) with draggable handles, exact Split and Trim, joined cubic spans and editable SVG paths — complete
- [Spline](editing.md#spline) through editable fit points, with smooth closure and SVG round trips — complete
- [Elliptical arc](editing.md#elliptical-arc) with signed sweeps, native Split and Trim results, editable endpoints and SVG support — complete
- [Ellipse](editing.md#ellipse) with rotation, editable radii, object snaps and SVG import and export — complete
- [Linear dimensions](editing.md#linear-dimensions) with aligned, horizontal and vertical measurements, interactive placement and editable offsets — complete
- [Radius and diameter dimensions](editing.md#radius-and-diameter-dimensions) with curve picking, live label placement and editable leaders — complete
- [Angular dimensions](editing.md#angular-dimensions) from two lines or three points, with live arc placement and reflex angles — complete
- command line plus absolute, relative Cartesian, and relative polar point entry — complete
- shared command engine for interactive and UI-independent drawing input — complete
- complete single-line commands for geometry, transforms, selection, layers and drawing aids — complete
- multiline command execution and [drawing scripts](editing.md#drawing-scripts) — complete
- group script edits into one undo and redo transaction with rollback on error — complete
- [numeric variables and mathematical expressions](editing.md#variables-and-expressions) in the command bar and scripts — complete
- [Command history and keyboard shortcuts](editing.md#command-and-coordinate-entry) for focusing the command bar, repeating tools and correcting polylines — complete
- [named geometry and construction functions](editing.md#named-geometry-and-construction-functions) — complete
- [entity inspection and validation](editing.md#inspection-and-validation) in commands and scripts — complete
- [entity properties panel](editing.md#entity-properties), live previews and undoable property edits in commands, scripts and MCP — complete
- endpoint, midpoint, center, and intersection snaps for straight segments, circles, and arcs — complete
- orthographic and polar tracking — complete
- precision geometry and spatial indexing

## Documentation and interchange

- external references with repairable relative paths
- print layouts, viewports, associative dimensions, styles, and PDF output
- [SVG export](editing.md#exporting-svg) for all current drawing entities — complete
- [SVG import](editing.md#importing-svg) as editable geometry with layer styles and single-step undo — complete
- DXF interchange
- drawing recovery and history browser

## Extensibility and production readiness

- optional [local MCP server](mcp.md) with read, edit and save permissions — complete
- plugin API and command discovery
- large-drawing performance benchmarks
- accessibility, localization, signing, installers, and crash recovery

Priorities will be tracked in GitHub issues once the public repository is established.
