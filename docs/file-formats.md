# DatumForge file formats

DatumForge stores projects, drawings and drawing templates as UTF-8 JSON.

## `.dftemplate`

Version 1 contains `formatVersion`, `description` and a self-contained `drawing`. The file name identifies the template in the library. The drawing holds the model geometry, named views, layers, units, lettering, dimension style and a fresh Model layout with the selected layout's drafting settings. Paper sheets, project membership, revision history, pan, zoom and panel arrangements stay out of the template.

Each instance gets a new drawing ID and layout ID. Layer, entity and view IDs are local to the copy so references stay intact. The instance stores no link back to its template. Project instances keep their Model layout in the project manifest.

## `.dfproj`

The project manifest contains a stable project ID, settings and arbitrary properties, layout definitions, and relative references to drawings. Each layout stores its viewport background, grid visibility, spacing, opacity (0–1) and subdivisions, line-weight visibility and scaling, snapping aids toggle, orthographic and polar-tracking state, polar-angle increment, object-snap state, enabled object-snap modes, and an ordered list of viewport modules with their resized widths. Layouts saved before the snapping aids toggle was added default to enabled and keep their individual settings. Transient pan and zoom positions are deliberately excluded and stored in the user's local DatumForge settings instead. Drawing paths must resolve inside the directory containing the project file.

Each entry in `drawings` links a drawing ID and display name to a separate `.dfdraw` file. Blank drawings use the project's default units. Drawings created from a template keep its units and drafting settings. File names can differ from display names to avoid collisions. Layouts are grouped by `activeDrawingId`. When reading older projects, layouts without an assigned drawing belong to the first drawing, and a drawing without any matching layouts receives a Model layout.

The optional project settings `defaultGridSpacing`, `defaultShowGrid` and `defaultSnapToGrid` initialize the Model layout for blank drawings. Spacing is in drawing units. When omitted, spacing is 25 and both switches are on. Existing layouts keep their own values. These additive settings are compatible with project format version 1.

## `.dfdraw`

A drawing stores its ID, optional owning project ID, units, layers, geometry, annotations, hatches and named views. Each entity refers to its layer by ID. The drawing also stores its `dimensionStyle` and `letteringFont`. A missing font name defaults to osifont.

An arc stores three ordered points, starting at one endpoint, passing through a point on the arc and finishing at the other endpoint. A rectangle stores four ordered corners so rotation and reflection preserve its shape. Text stores its content, insertion point, model-space height and rotation in degrees.

The optional `activeLayerId` identifies the layer for new geometry. If the ID is missing, unknown, hidden or locked, DatumForge uses the first visible, unlocked layer in drawing order. If no layer qualifies, the drawing has no current layer until one becomes editable.

## Compatibility and history

Drawing format 21 adds an optional `modelLayout` to preserve the drafting settings of standalone drawings created from templates. Its `activeDrawingId` belongs to that drawing. Drawings without this field continue to use their existing format versions.

Paper layouts use the `sheets` list in project format 2 or standalone drawing format 20. Documents without sheets can still use the earlier versions. A sheet stores its paper, orientation, margins and optional title block. Each viewport references a drawing ID and optionally a named view ID. Position and size use millimetres from the upper left. Rotation is counterclockwise in degrees, the center uses model units, and scale is paper length divided by real length (zero fits automatically). Hidden layer IDs and viewport locks belong to that viewport. Printer presets live in user settings.

Each document has a numeric `formatVersion`. The application reads its current or older versions and rejects newer versions to avoid silent data loss. Newly introduced optional layout fields use safe defaults when loading files created before those fields existed.

Drawing format version 2 adds the three-point `arc` entity kind. Version-1 drawings remain readable and are upgraded when next saved.

Drawing format version 3 expands rectangles from two opposite corners to four ordered corners. Version-1 and version-2 rectangles remain readable and are expanded when transformed or next saved.

Drawing format version 4 adds text height and rotation. Text from earlier drawings remains readable and receives a safe default height when next saved.

Drawing format version 5 adds placed [linear dimensions](annotations.md#linear-dimensions). The two stored points remain the measurement references. An absent `dimensionAxisDegrees` means aligned. Horizontal uses 0° and vertical uses −90°. A transform can produce another angle. The signed `dimensionOffset` measures distance from the first point along the left normal to the axis and defaults to zero. Earlier dimensions load aligned with zero offset.

Drawing format version 6 adds [radius and diameter dimensions](annotations.md#radius-and-diameter-dimensions). A missing `dimensionKind` means linear. For `radius` and `diameter`, the two points are the center and label placement. Both store the measured curve's radius in `radius`. The diameter label displays twice this value. Version 6 did not store source references.

Drawing format version 7 adds [angular dimensions](annotations.md#angular-dimensions). For `dimensionKind` set to `angular`, the three points are a point on the starting ray, the vertex and a point on the ending ray. The arc runs counterclockwise from the starting ray to the ending ray, which preserves reflex angles. `radius` sets the arc size.

Drawing format version 8 adds [ellipses](drawing.md#ellipse). The two points store the center and the tip of the first axis. Their distance sets the first radius and their direction sets the rotation. `radius` stores the perpendicular radius.

Drawing format version 9 adds [elliptical arcs](drawing.md#elliptical-arc). They use the ellipse center, axis tip and perpendicular radius with two local parameters in radians. `ellipseStart` defaults to zero. `ellipseSweep` is signed and must be nonzero and shorter than one full turn. Positive sweeps run counterclockwise.

Drawing format version 10 adds [splines](drawing.md#spline). The `points` list contains at least three distinct fit points. Repeating the first point at the end closes the curve. DatumForge computes the cubic spans using centripetal Catmull–Rom interpolation with one-sided tangents at open ends and periodic tangents on closed curves.

Drawing format version 11 adds [Bézier curves](drawing.md#bézier). The `points` list starts with an anchor. Each cubic span adds two control points and an end anchor. Adjacent spans share the anchor between them. The last anchor equals the first on a closed path. A handle may coincide with its anchor. A span with all four points identical is invalid.

Drawing format version 12 adds a drawing-wide `dimensionStyle` with filled arrowheads, inline linear text, hidden unit suffixes and optional decimal precision. Existing drawings use Classic.

Drawing format version 13 adds `Leader`. Its two points are the arrow tip and the landing. Notes store `text`, and hole callouts store `holeCount` and `radius` for dimension formatting.

Drawing format version 14 adds `CenterMark` (center and one arm tip) and `Centerline` (two endpoints). Their solid cross and center dash patterns take precedence over the layer line type.

Drawing format version 15 adds `Hatch`. Its first point is the pattern origin. The remaining points store closed boundary snapshots in loop order. Each loop records its source ID, point count and whether it is a circle (center and radius tip). The hatch definition stores pattern, spacing, angle in degrees and associativity. Existing independent hatch lines stay lines.

Drawing format version 16 adds an optional `view` to each member with a shared ID, name and geometric scale. `measurementScale` defaults to 1 and divides displayed lengths for scaled dimensions and counted leaders. Angular values stay in degrees. DatumForge SVG groups and shapes carry view and measurement metadata. Import assigns new view IDs.

Drawing format version 17 stores each view once in the drawing's `views` collection. Each record has an ID, unique name, sheet-space `origin`, scale, rotation in degrees, visibility and ordered `memberIds`. Geometry stays in sheet coordinates and retains its layer and draw order. A member can belong to one view. Text can carry a `viewCaption` value to follow the view name or detail scale. Older captions remain plain text.

Loading version 16 consolidates inline records by ID and numbers duplicate names. Saving upgrades the file to at least version 18, which earlier builds cannot open.

Version 18 groups the source geometry and destination caption of a drawing marker by a shared `marker` ID, kind and letter. The target caption retains its own view membership. Older section and detail graphics stay independent.

Version 19 extends `dimensionStyle.precision` to 7–12 decimal places. Only drawings using this range require version 19. Older readers reject these drawings to protect the style. To share with version 18 readers, select Auto or 0–6 places and save a copy. Changing display precision preserves model coordinates. SVG carries the same setting as `data-precision`.

Leaders can have a feature attachment. Index −1 identifies a circle rim and `otherHoles` lists the remaining circle IDs in a counted callout. A detached leader keeps its points, text and last measured radius.

An illustrative view uses `notToScale` (SVG `data-view-nts`). It retains a numeric scale for geometry transforms and suppresses computed dimension values until recalibrated.

The optional dimension flag `isReference` (SVG `data-reference`) adds REF to the rendered label independently of its text template.

[Mechanical drafting](mechanical.md) also supports linked dimensions and projections. The optional `attachment` stores a first and optional second reference by source GUID and zero-based vertex index. Circles use center, west, east, south and north in that order. A radial link uses the picked curve and resolves its center and radius. Two-line angles store the source lines in ray order. Index 0 points toward the line start and 1 toward its end. On projected edges, `vertical` selects which coordinate follows the source. Geometry is saved in full. For drawings still in version 14, earlier builds can display this geometry but lose links on save and show the literal `<>` measurement placeholder. SVG retains the dimension template without dimension links. Project layouts optionally store an isometric `trackingPlane`.

### Project history

Choose **File → Version History** with a saved drawing or project open. For projects, switch between **Whole project** and **Active drawing**. Select a timestamped revision to preview it. **Compare with current** shows two read-only views. Each lets you choose a drawing and pan, zoom or fit its contents. **Open as copy** opens a new untitled drawing or asks for a new project folder name. **Restore** asks for confirmation before replacing the open content.

To keep a milestone, enter a name and optional description and choose **Create checkpoint**. This captures your current work, including unsaved edits, regardless of which revision you are previewing.

When `settings.createHistoryOnSave` is enabled (the default), a project save copies the previous version of each existing file before replacing it. The manifest goes into `.datumforge/history/project/` and the drawings go into `.datumforge/history/drawing/`. A newly created file has no previous revision to copy.

Standalone saves also archive the previous drawing in `.datumforge/history/drawing/` next to the file. The first save has no previous version. Keep this folder private when sharing a directory.

Each snapshot adds an entry to `.datumforge/history/index.json`. Optional `ownerId` and `batchId` fields group a manifest with the drawings captured during the same save. Earlier drawing snapshots remain readable. Earlier manifests have no reliable drawing association, so they stay out of whole-project previews. Missing files are skipped. Named checkpoints store the current in-memory state, a `checkpoint` name and an optional `description`. They are exempt from automatic cleanup.

Automatic history defaults to 100 prior revisions and 512 MiB per standalone drawing or project. Cleanup removes the oldest automatic batches and their index entries on the next save. A project’s positive `settings.historyLimit` also caps its revision count. Zero or less disables the project count cap. [Recovery copies](user-data.md#temporary-drawings) are separate. Keep independent backups of important files.

Restoring a version stages unsaved changes and clears undo history for replaced drawings. A protected checkpoint preserves any unsaved edits before replacement. Saving the restored document continues its current revision sequence. Whole-project restore uses current drawing paths, assigns fresh paths to reintroduced drawings and leaves files removed from the manifest on disk.

Before saving a restored document, DatumForge checks the saved identity, revision and update time again. If another instance has saved changes, create a named checkpoint of your work, then open that checkpoint as a copy. The check does not lock the files against concurrent writers.

### Compatibility for integrations

The format is pre-1.0 and may change. Pin a DatumForge release and validate `formatVersion` when building a long-lived integration.
