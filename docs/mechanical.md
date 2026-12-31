# Mechanical drafting

[Editing guide](editing.md) · [Dimensions, leaders and text](annotations.md) · [Command bar reference](commands.md)

Choose a tool on the ribbon and review its preview before applying. Select source objects first for operations that depend on existing geometry. The command under the preview can be copied. Applying a tool adds the command to the current drawing's history. Distances use drawing units. Each operation is one undo step.

| Tab | Tools |
| --- | --- |
| Insert | Spur gear, Holes, Guides |
| Annotate | Edit (dimensions and leaders), Hatch, Symbols |
| Drafting | Views, Manage, Project, Pictorial, Refresh, Plate, Axial, Cut line, Detail, Marker, Relabel, Designer, Add row |
| View | Views opens the View Manager, also available through Drafting → Manage |

In Drawing views, search by tool name or command. The smaller dialogs use a drop-down to switch between related operations. All existing `DRAFT` commands remain available in the command bar and scripts.

## External spur gears

Choose **Insert → Spur gear** to open the Gear Generator. Change the tooth count and module on the left to see the pitch, base, tip and root diameters update below the preview. Use **Fit gear** to inspect the teeth or **Fit all** to see existing geometry. Toggle **Command** to view and copy the generated drafting command.

Choose **Place in drawing** to work in the main viewport.

1. Move the outline and optional bore to the center you want. Click a snap point, type a coordinate such as `40,-8` and press **Enter**, or press **Enter** alone to use the dialog center.
2. Aim the highlighted first tooth and click, or type an angle in degrees and press **Enter**. Positive angles turn counterclockwise from +X. Press **Enter** alone to keep the dialog rotation.

Grid and object snaps apply to both picks. Orthographic and polar tracking can guide the rotation. You can type on the canvas or in the command bar. The command bar also accepts a direction point relative to the center, such as `@10,10` for 45°. **Esc** cancels either step.

For immediate placement, set the center by clicking the dialog preview or editing X and Y, enter the rotation, then choose **Create at X,Y**. This option also works when the Viewer is hidden.

Run `DRAFT GEAR 24 2 20 10 40 -8 3` to draw a 24-tooth gear with module 2, a 20° pressure angle and a Ø10 bore at (40, −8). The first tooth points 3° counterclockwise from positive X. The command selects the closed profile and the separate bore circle together. Use **Move** to position them as a pair or **Undo** to remove both.

An interactive placement records the final center and angle as a complete `DRAFT GEAR` command for replay. The center and first-tooth direction are temporary until confirmed. The outline and optional bore share one undo step.

The shortest form is `DRAFT GEAR 24 2`. Supply the following numbers in order, with no source selection required.

| Parameter | Values |
| --- | --- |
| Tooth count | Whole number from 6 to 256 |
| Module | Positive pitch diameter divided by tooth count, in drawing units |
| Pressure angle | 10° to 30°, default 20° |
| Bore diameter | Default 0 for no bore. The circle must clear every segment of the root outline. |
| Center X and Y | Supply both coordinates or omit both for the origin |
| Rotation | Degrees counterclockwise, default 0 |

For module *m* and tooth count *z*, the pitch diameter is *mz*, the tip diameter is *m(z + 2)* and the root diameter is *m(z − 2.5)*. The base diameter is the pitch diameter times the cosine of the pressure angle. The tool uses an unshifted profile with zero backlash. See the [involute tooth thickness equations](https://www.tec-science.com/mechanical-power-transmission/involute-gear/calculation-of-involute-gears/).

The editable polyline samples the involutes and circular lands with straight segments. Where the root lies below the base circle, radial lines connect the flanks to the root. The tool omits cutter fillets and [undercut](https://khkgears.net/new/gear_knowledge/gear-nomenclature/number-of-teeth.html) and flags tooth counts at risk of undercut. Treat the result as drafting geometry. Check the cutter profile and clearance separately before manufacturing.

## Views and detail scales

Open **Drafting → Manage** or **View → Views** for the View Manager. Search named views, compare scales, angles and object counts, or inspect a view in isolation. The preview includes members on hidden layers. Scroll to zoom or drag with the middle button to pan. **Locate** selects visible members and fits them on the sheet. **Edit** opens the view tools with that view selected. Show and Hide apply immediately and each has its own undo step. In the drafting preview, use **Fit selection** to inspect small features and **Fit all** to check placement.

Select the geometry, annotations, centerlines and hatches for one perspective. Open **Drafting → Views → Create view**. Enter a unique name and the scale already drawn. For a lug drawn at three times actual size, enter 3. Creating the view leaves the geometry in place. The command equivalent is `DRAFT VIEW "Mounting lug" 3`. Omitting the scale in the command uses the selected measurements' common scale or 1.

Click any member to edit it individually. **Properties → Select view** selects its visible companions. **Modify → Select → Select by view** and `SELECT VIEW "Mounting lug"` also recall a view. Use **Drafting → Views** to preview a change before applying it. For commands that operate on one view, select one of its members first.

- `DRAFT ADDVIEW "Mounting lug"` adds the selection. `DRAFT REMOVEVIEW` releases just the selected members. Removing the last member retires the view. Undo restores it.
- `DRAFT RENAMEVIEW "Left lug"` preserves the view ID. A copy gets a separate ID and an available name.
- `DRAFT PLACEVIEW 100 50` moves the origin to X 100, Y 50. The origin starts at the center of the geometry bounds and stays fixed when adding annotations.
- If an existing view was drawn at 3:1 but has no scale information, use **Calibrate view** or `DRAFT CALIBRATEVIEW 3`. This sets the scale for current and future measurements without moving the geometry. It replaces any manual scale overrides on dimensions and counted leaders.
- Use a ratio such as `3:4` for a reduced drawing. `INSPECT` shows sheet geometry alongside calibrated lengths, areas, diameters and displayed dimension labels. Coordinate calculations and `MEASURE` still use sheet geometry.
- Enter `NTS` as the drawn scale in **Create view** or **Calibrate view** for an illustration. Automatic captions, calculated dimension labels and counted callouts indicate NTS. Literal notes stay unchanged. Calibrate with a numeric scale to restore measurements before making details or projections.
- `DRAFT ROTATEVIEW 90` sets the orientation to 90° counterclockwise. `DRAFT SCALEVIEW 0.5` sets the scale to 1:2. Both act around the view origin. Rescaling keeps dimension values, text heights and hatch spacing. A whole-view transform requires visible, unlocked member layers.
- `DRAFT HIDEVIEW "Left lug"` excludes the view from the canvas, snapping, selection, zoom to fit and SVG. `DRAFT SHOWVIEW "Left lug"` restores it. Layer visibility remains independent.

- `DRAFT CAPTION Auto 3.5` centers the view name below the geometry. Automatic captions follow renames and generated detail captions also follow scale changes. Editing the text turns it into a custom caption. Use quoted text instead of Auto to create a custom caption directly.
- `DRAFT ALIGN X Front` moves the selected view horizontally to match the center X of Front. Use Y for a common center height. Captions travel with the view. Make all its layers visible and editable first.
- `DRAFT UNGROUP` removes view membership. Dimensions retain their measurement scale.

### Section and detail markers

Generated sections and details share a marker between the source graphics and destination caption. Pick a letter, boundary, cutting line or caption and choose **Drafting → Relabel** (`DRAFT RELABEL C`). Both ends change together. A default view name follows the new letter. A custom name stays intact. `SELECT MARKER` selects the source graphics together for moving. Editing label text manually releases that label.

To mark an existing view, select the source geometry, then choose **Detail marker** (`DRAFT DETAILMARK Lug B`) or **Section marker** (`DRAFT CUTMARK Side A Horizontal Mid`). A horizontal cut takes a Y coordinate, a vertical cut takes X. These tools add the source symbol and an automatic caption below the destination. They leave the existing destination geometry unchanged.

For an enlarged lug, select the features to reproduce, including any dimensions. Run `DRAFT DETAIL B 3:1 150 0` to place a 3:1 copy 150 units to the right. A ratio sets the final scale even on a reduced source. A plain number multiplies the source scale, so `3` on a 1:2 view produces 1.5:1. Create, calibrate and rescale view also accept ratios.

The tool adds a circle and letter at the source, then selects the enlarged geometry and its caption for **Move**. The detail preserves text height and hatch spacing. It includes whole selected objects. The circle identifies the source region and does not crop crossing geometry. The copy is independent of later edits to the source.

Dimensions and counted hole labels report the original size. A new linear dimension inherits a view when both ends match visible features in that view. A radial dimension follows its picked curve. Hatches made from boundaries in one view join that view. With overlapping views, add the dimension to the intended view explicitly or set **View scale** in Properties. A sheet's print scale is separate.

## Orthographic views

**Insert → Guides** opens construction guides directly. Use **Drafting → Project** for projected edges, isometric or oblique views and construction guides. **Refresh** opens the linked-edge refresh preview.

- `DRAFT PROJECT Down 20 50` starts projected edges 20 below the selection, extending 50 farther. Directions are Up, Down, Left and Right.
- Projected views start at the source scale. After unlocking a projection that missed an edit, select a member of its view or the source view and choose **Refresh projection** (`DRAFT SYNC`). Existing linked edges return to their source coordinates while retaining depth. Dimensions on those edges update in the same undo step.
- `DRAFT GUIDES Right 0 100` creates snap targets on a dotted, non-printing Construction layer. Hide the layer to clear the view.

Use original linework, rectangle corners, polyline vertices, three-point arc points or circles. Circles project the centerline and both extremes. Coincident stations use the first source. Draw the cross edges and decide which edges are hidden yourself.

Source moves, transforms and property edits update the shared coordinate, leaving the view depth fixed. Moving a whole view preserves matching links. Moving an edge off its station detaches it. Copy the sources together with their edges to retain internal links. Locked targets and erased sources leave the last geometry in place. Operations that replace a path, including split and trim, detach its references. Undo restores them.

## Hatching and plate sections

Open **Annotate → Hatch** and click inside the part in the preview. The smallest enclosing outline becomes the outer boundary. Nested loops alternate between holes and islands. To control exactly which outlines participate, select them before opening Hatch. **Use selection** restores that choice after a preview click. Circles, rectangles, ellipses and closed polylines, splines and Bézier paths work. Join loose lines first. Use explicit selection for overlapping outlines.

Choose a pattern sample, adjust spacing and angle, and click **Create hatch**. The result is one object on the active editable layer. **Center pattern** starts the pattern at the center of the boundary bounds. Clear it to enter a shared origin across adjacent sections. For example, select the outlines and run one of these commands.

| Command | Result |
| --- | --- |
| `HATCH` | Parallel lines spaced 3 units apart at 45° |
| `HATCH 4 30 Crosshatch` | Two perpendicular sets of lines |
| `HATCH 6 45 Steel 0 0 On` | Paired lines aligned to the drawing origin |
| `HATCH 6 45 Brass 0 0 Off` | Triplets with independent boundaries |
| `HATCH 3 45 Solid` | Solid fill behind the linework. Angle and spacing have no visible effect. |

`DRAFT HATCH 3 45` remains available. Select a stroke or click inside a solid to edit **Pattern**, **Spacing**, **Angle**, **Origin**, **Layer** and **Associative** in Properties. Drag the origin grip to shift the pattern. **Explode** turns patterned hatches into individual lines and solid fills into boundary copies.

**Follow boundaries** is on by default. Editing an outline updates the hatch in the same undo step. Move or copy the hatch together with all its boundaries to keep the links. Moving it separately, losing a boundary or changing a boundary into an unusable shape leaves a detached hatch. Setting **Associative** back to **On** follows the original outlines again if they still exist. A locked hatch layer prevents automatic geometry edits.

### Plate section

On **Drafting**, choose **Plate**, **Axial** or **Cut line** to open Sections. **Detail**, **Marker** and **Relabel** open Details. Change the operation in the drop-down without leaving the dialog.

`DRAFT SECTION Mid 20 25 3 A` cuts horizontally at mid-height (or enter a Y coordinate). A 20-thick section appears 25 below the selection with hatch spacing 3, cutting arrows and a section label. Select the outline and through cuts only. This assumes a uniform extrusion, so omit stepped recesses, blind holes and thread symbols. The new hatch follows the generated section outlines. Changes to the original view do not regenerate the section.

### Axial section

Select a closed end profile, a through-bore circle and a larger concentric seat circle. For example, with a Ø44 bore and Ø64 seat, `DRAFT AXIAL 88 20 6 50 25 3 A` creates an 88-unit body with a seat 20 deep from the left end and a Ø6 oil hole centered 50 from that end. The section starts 25 units to the right and uses hatch spacing 3. The last argument is the cut letter.

The vertical cut through the bore center must cross one continuous outer profile. This model extrudes that height along the axis, with one optional end recess and one straight oil passage from above. Set seat depth to zero and omit the seat circle for a plain bore. Set oil diameter to zero for no passage. The generated view includes centerlines, a caption and an editable hatch. The cut arrows remain on the parent. Regenerate the section if the parent geometry changes.

## Machining details

### Holes

Open **Insert → Holes**. On a blank drawing you can leave **Through hole** selected, enter the full opening diameter, choose **Place in drawing** and click the center. Grid and object snaps work here. You can also type `30,40` and press **Enter**. **Esc** cancels placement.

- **New hole** draws the opening and its details. For exact placement, type the center coordinates or click the preview, then choose **Create at X,Y**. Use **Fit all** to see the rest of the drawing.
- **Use existing circles** keeps the original openings. Select circles before opening Holes or click their edges in the preview. The list shows the object number, diameter and center. Click again to remove a circle. Gold shows your choices and blue shows the proposed additions. Choose **Apply to circles** to confirm.

| Hole type | What to enter |
| --- | --- |
| Through hole | Choose a **Screw size** and **Clearance fit**, or enter the opening diameter directly. |
| Counterbore | The smaller opening, then the wider recess diameter and depth to its flat bottom. |
| Countersink | The smaller opening, then the widest diameter at the surface and the full angle between the two slopes. |
| Tapped hole | Choose a **Metric size** and **Pitch (mm)**. The drill diameter updates automatically. Pitch is the distance between adjacent threads. |

**Add center marks** and **Add size note** are both on by default. Clear either checkbox independently, or clear both for just the hole geometry. Choose **Left** or **Right** to position the note. The top view alone does not show recess depth, countersink angle or thread pitch.

For an existing **Through hole**, select at least one of the two options because the opening is already drawn. Counterbores, countersinks and tapped holes can add just the recess or thread geometry. Existing marks and notes stay in place.

For a **clearance hole**, choose **Through hole** and select **M6** under **Screw size**. The **Normal** fit gives a 6.6 mm opening. Choose **Close** for 6.4 mm or **Loose** for 7 mm. The preview and size note show the actual opening in drawing units. Changing the screw size keeps the chosen fit. Typing an opening diameter switches back to **Custom**.

The 51 screw sizes from M1 to M150 follow [ISO 273](https://www.iso.org/standard/4183.html). **Close**, **Normal** and **Loose** correspond to the fine, medium and coarse clearance series. For a counterbore or countersink, these settings size only the straight opening. Enter the recess or mouth dimensions separately. With **Use existing circles**, the dialog compares the selected openings with the suggested clearance and keeps their original diameters.

For a new **Tapped hole**, choose **M6** under **Metric size**. The first pitch is coarse (1 mm with a 5 mm drill). Select **0.75 · Fine** under **Pitch (mm)** to change the drill to 5.2 mm and the note to `M6 × 0.75 THRU`. The preview and the placed hole show the drilled opening, thread arc and note.

Each size lists its available pitches. Changing the size starts at its coarse pitch. The drill diameter follows the drawing units, while thread diameter and pitch always use millimeters. Choose **Custom** to type an unlisted pitch and drill size. Editing the thread or drill diameter also switches to **Custom** and keeps the current pitch.

**Use existing circles** keeps the actual openings. When a preset differs from the selected opening, the dialog shows the suggested drill and the existing diameter. The thread diameter must still exceed the opening.

The 114 fine pitches across 32 nominal sizes from M2.5 to M68 use [Gühring’s DIN 336 cutting-tap drill chart](https://www.guhring.com.mx/pdf/download?path=%2Fsite%2Fgenerals%2Fcat_technical.pdf) and [VÖLKEL’s drill size tables](https://voelkel.com/media/b1/12/e1/1788161996/13_Technische%20Information_Kernlochma%C3%9Fe.pdf?ts=1788161996). The M1–M68 coarse presets use [Thürmer Tools’ metric coarse cutting-tap chart](https://www.thurmer.com/special-sizes-faq/), with a 10.2 mm M12 drill from [Rapid Manufacturing’s tap drill chart](https://rapidmanufacturing.com.au/tools/metric-tap-drill-chart). These are drafting defaults for cutting taps. Check the tap manufacturer's recommendation for your material and process, especially for forming taps.

Use `DRAFT HOLE 8 30 40 Right` to create a through hole of diameter 8 at (30, 40), a center mark and a note on the right. Append a feature, for example `DRAFT HOLE 8 30 40 Right COUNTERBORE 14 6`. The opening and all annotations share one undo step. Use `DRAFT THROUGH Right` on existing circles to add just the marks and note.

Use `None` in place of `Left` or `Right` to omit the note and leader. For example, `DRAFT HOLE 8 30 40 None` creates an opening and center mark. On existing circles, `DRAFT THROUGH None` adds only center marks.

Append `NOMARK` to omit center marks. For example, `DRAFT HOLE 8 30 40 None NOMARK` draws just the circle. On existing circles, `DRAFT THROUGH Right NOMARK` adds only the shared note.

For selected circles of equal diameter, the following commands add the feature with optional center marks and a shared note with the hole count.

- `DRAFT COUNTERBORE 14 6 Right` specifies outer diameter and recess depth.
- `DRAFT COUNTERSINK 16 90 Left` specifies outer diameter and included angle in degrees.
- `DRAFT TAP 10 1.5 Right` draws a three-quarter thread arc for a through thread. Both nominal diameter and pitch are in millimeters, even in an inch drawing.

### Mechanical symbols

Select a single line and open **Annotate → Symbols** for `DRAFT DATUM A Left` or `DRAFT FINISH 3.2 Left`. Side follows the line from start to end. Surface roughness is Ra in µm. Symbols and notes are static drafting aids. Check dimensions, thread sizes and machining requirements against your part specification.

## Dimensions and leader placement

Choose **Annotate → Dimensions → Edit** to preview a tolerance, reference flag, spacing change, link or detachment on the selection.

Set **Properties → Reference** to **On** or use `DRAFT REFERENCE On` for informational dimensions. The REF suffix follows the live measurement and any tolerance. Turning it off leaves both intact. Search for `Dimension REF` in the object browser to review them together.

Snap a note arrow to a unique vertex, circle center or rim to keep the tip attached as the source moves. The landing stays in place. Select equal circles before **Leader** to create a counted callout that follows the nearest rim and updates its diameter. If a hole is erased or sizes diverge, the callout freezes at its last value. Check for **Free** leaders in **View → Objects**. To reconnect, select the leader and all matching circles and choose **Link**. Counterbore, countersink and tap notes have attached arrows and retain their literal machining specifications.

- Linear dimensions automatically follow unique endpoints, vertices, circle centers and quadrants. Radius and diameter dimensions follow the picked circle or arc. Angular dimensions follow two picked lines. Check **Linked** in Properties. Shared corners can inherit a scale without an unambiguous link.
- In **View → Objects**, search visible objects by sheet ID, type, layer, view, text or status. For example, enter `Lug Dimension Free` and choose **Select matches**. Changing the filter drops selected rows outside the results. **Locate** fits the selected objects on the sheet.
- Select one or more dimensions and use **Link** or `DRAFT LINK` to match their visible sources in the same view. The browser previews sources in gold and lists their IDs. If a match is ambiguous, Ctrl-click the intended geometry too. For concentric holes, check the circle diameter in the list. A failed batch leaves every dimension untouched.
- **Detach** or `DRAFT UNLINK` freezes a measurement. Copies and details keep internal dimension links when all sources are copied. Erasing a source freezes the measurement. Undo restores the link.
- Select dimensions and use `DRAFT TOLERANCE ±0.02`, `DRAFT TOLERANCE H7` or `DRAFT TOLERANCE Clear`. This replaces any label override. In custom dimension labels `<>` means the current measurement. Units follow the suffix.
- `DRAFT SPACE Positive 10` places parallel dimensions above or right of the reference points, sharing rows for adjacent spans. Negative uses below or left. Leader landings align separately on each side, spaced around their original mean height.

The viewport keeps labels at their annotation positions, even when they overlap other labels or ordinary text. Use **Space annotations** to move leader landings clear of visible text in the saved drawing and SVG. Check the preview for crowded layouts.

## Isometric tracking

In **Snapping aids → Tracking**, choose an isometric plane to enable Ortho for that plane. Top uses the two 30° slopes. Left and Right use vertical and one slope. Object snaps still take priority. Switch back to horizontal and vertical for regular Ortho.

## Pictorial views

Choose **Drafting → Pictorial** to open Projection with the isometric and oblique settings selected.

`DRAFT ISO Top 150 0 20` projects a copy around the selection center, shifts it by X and Y, and adds 20 of depth. Choose Top, Left, Right or Cabinet (half-depth at 45°). Use zero depth for a flat face. Circles and arcs project to editable ellipses and elliptical arcs.

Depth works on a single circular or elliptical face, or one rectangle with detail on its front face. Only the outside extrusion edges are generated. Interior details stay on the face. The view is a static 2D copy.

## Sheet templates

Use [File → Sheet output](output.md) for paper-space layouts, printing and PDF export. Its optional title block shares the Sheet Designer template. If you already drew the frame and title block in model space, leave the additional paper frame off.

Open **Drafting → Designer**. Enter the paper size, scale and title block information. Choose **Fit title block** to inspect lettering and **Fit all** to return to the whole sheet. **Create sheet** adds the frame and title block together.

`DRAFT SHEET A3 Auto BH-160 "Bearing housing" "6061-T6" A` creates an editable landscape sheet and title block around visible printable geometry. Choose A4, A3 or Letter. Auto chooses a whole-number scale denominator of at least one. Supply a denominator instead of Auto to set the scale. The drawing stays at model size. Check label clearance in the preview and use the indicated scale when printing.

To extend the block, select its top horizontal edge, a rectangle, or the generated title block. **Drafting → Add row** or `DRAFT ROW SCALES "Detail B 3:1" Auto` adds a fitted row above it. Auto uses one eighteenth of the width for the row height. Enter a height instead for custom spacing. Repeat with the new row selected to stack another row. Check clearance above the block before applying.
