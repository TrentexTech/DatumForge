# Layers, selection and properties

[Editing guide](editing.md)

Work on a [layer](#layers), [select objects](#selection), then reshape them with [grips](#interactive-grips) or type exact values in [Properties](#entity-properties). For changes to several objects at once, see [Modify tools](modify.md#modify-tools).

## Layers

Creating a layer, switching the current layer, changing visibility or locking, and applying layer properties each take one **Undo** step. Undo also restores the previous current layer. A new edit clears **Redo**. A script run with **One undo step** keeps its layer and geometry changes together.

The **Layers** panel shows the current layer at the top and highlights its row with a green background and a vertical line on the left. Click a layer name to draw on it, or click **+** to add a layer and make it current. If the panel is closed, restore it with **View → Layers**.

- New geometry goes onto the layer that is current when you finish the operation. Changing the current layer leaves existing objects on their original layers.
- To reassign existing objects, select them in the viewport, click **Move to layer** at the bottom of **Layers**, then choose a visible, unlocked layer. The number on the button is the selection count. The objects keep their positions and take on the destination layer’s appearance. The current drawing layer stays the same.
- Locked objects and objects already on the destination layer stay where they are. After a successful move the selection clears. **Undo** restores all moved objects to their original layers in one step.
- Click the pencil on a layer to edit its name, color, line type and line weight. Names must be unique within the drawing. Choose a color swatch or type a six-digit hex value such as `#46D9F0`. Choose a weight preset or enter a positive value in millimeters using a decimal point or comma.
- Check the stroke preview, then click **Apply** to update existing objects on the layer and future objects drawn on it. Editing a layer keeps the current layer and selection unchanged. **Cancel** or **Esc** discards the edits.
- Use the eye to show or hide a layer. Use the padlock to protect its objects from edits. Visible locked layers remain available for object snapping.
- Hiding or locking the current layer makes the first visible, unlocked layer current. If none are available, show and unlock a layer or add one to continue drawing.

Each drawing remembers its current layer and layer properties when saved.

### Deleting a layer

Click the **trash icon** on a layer and review the object count. Unlock a locked layer before deleting it. The last layer in a drawing cannot be deleted.

- If the layer contains objects, choose a visible, unlocked destination to keep them. They retain their geometry and take on the destination layer’s appearance. To remove the objects as well, explicitly select **Delete the objects too**.
- If you delete the current layer, the destination becomes current. Without a destination, the first visible, unlocked layer becomes current if one is available.
- **Cancel** or **Esc** leaves the drawing unchanged. **Undo** restores the layer and its objects in one step.

## Selection

- Click an entity with **Select** to replace the current selection.
- Drag from left to right to select only entities fully enclosed by the blue selection window.
- Drag from right to left to select every entity touched by the green crossing window.
- While dragging, matching entities use the window's blue or green highlight to preview the pending selection.
- In **Select**, the green highlight previews what a click will select. A stroke under the center dot takes priority. If the dot is over empty space, the nearest stroke wins among objects whose paths are within 3 screen pixels. The topmost object wins ties.
- Hold **Ctrl** or **Shift** while clicking to toggle entities in the selection set.
- Selected entities use a cyan highlight. Editable objects show white [grips](#interactive-grips) in Select.
- Hidden-layer entities are not selectable. Locked-layer entities may be selected for inspection but are excluded from editing operations.
- **Escape** clears a pending distance first, then cancels the point operation and keeps its tool. With no operation active, **Escape** returns to Select. In Select it clears the current selection.

### Quick selection

Open the arrow beside **Modify → Select** to change the selection without editing the drawing. For example, pick a single hole and choose **Same type and layer** to select all circles on its layer. Use **Same type** to include circles on other visible layers.

| Menu item | Canvas shortcut | Command |
|---|---|---|
| Select all visible | Ctrl+A | `SELECT ALL` |
| Select all editable | | `SELECT EDITABLE` |
| Select last object | | `SELECT LAST` |
| Select by type | | `SELECT TYPE Circle` |
| Select by layer | | `SELECT LAYER "Outer rims"` |
| Select by view | | `SELECT VIEW "Detail B"` |
| Same type and layer | | `SELECT SIMILAR` |
| Same type | | `SELECT SAME TYPE` |
| Same layer | | `SELECT SAME LAYER` |
| Invert selection | Ctrl+I | `SELECT INVERT` |
| Previous selection | Ctrl+Shift+P | `SELECT PREVIOUS` |
| Clear selection | Ctrl+Shift+A | `SELECT NONE` |

With multiple examples, **Same type and layer** matches each pair separately. **Invert** selects the remaining visible objects. **Select all editable** excludes locked layers. When a Modify tool is collecting targets, these actions only consider objects that the tool accepts.

Use **Previous selection** after clearing a selection or moving a group to pick those objects again. It recalls the last nonempty set of objects, skips missing or hidden objects and resets when you switch drawings. It remembers whole objects, including when you originally picked individual Stretch vertices.

The shortcuts apply while selecting on the canvas. Shortcuts assigned in Settings take priority. In text fields, **Ctrl+A** still selects text. If a script uses a new option word as an object name, the name takes priority in `SELECT name`.

## Interactive grips

Select an object, then hover over a white square. The grip turns gold. Drag it and release to apply the green preview, or click once and pick the destination with a second click. **Esc** or right-click cancels the grip without clearing the selection. If the proposed shape is invalid, choose another point or cancel.

The cyan crosshair shows a gold badge for the grip's action. A line ending in a square marks a point you can reshape, four arrows move the entire object, a square on a corner resizes a rectangle, and a circle with a spoke changes the radius. During placement the badge follows the target, including when it snaps.

| Grip | What changes | Numeric input |
|---|---|---|
| Line endpoint | The opposite endpoint stays fixed | New line length from the fixed endpoint |
| Circle or ellipse center | The entire object moves | Distance to move |
| Elliptical arc endpoint | Slide the endpoint along the ellipse and keep the other end fixed | Distance from the original endpoint |
| Either end of an ellipse axis | The center, angle and other radius stay fixed | New radius for that axis |
| Any of four circle quadrants | The center stays fixed | New radius |
| Rectangle corner | The opposite corner and edge directions stay fixed, including on rotated rectangles | Distance to move the corner |
| Bézier anchor | Move the anchor and its attached handles together | Distance to move the anchor |
| Bézier handle | Adjust one end of a span while keeping the anchors fixed | Distance to move the handle |
| Spline fit point | Move the point and reshape nearby spans. The closing point follows the first grip | Distance to move the point |
| Polyline vertex | The adjoining segments follow the vertex. A closed polyline stays closed | Distance to move the vertex |
| Arc point | The arc passes through its three updated points | Distance to move the point |
| Text insertion point or dimension definition point | The chosen point moves | Distance to move the point |

Aim with the pointer, type a value and press **Enter**. For a length or distance, use **Tab** to enter an angle in degrees. For example, click the right grip of a circle and enter `35` to set its radius to 35 drawing units. To move a point by an exact offset, enter `@10,-5` in the command bar. Relative coordinates start at the grip's original position. Absolute coordinates such as `100,50` also work.

Grid, tracking and object snaps apply during placement. The object being edited is excluded from object snapping. Only the chosen object changes, even with multiple objects selected. **Undo** reverses the whole grip edit in one step. Hold **Ctrl** or **Shift** when clicking to toggle selection instead of starting a grip edit.

## Entity properties

Select geometry to replace the drawing summary in **Properties** with the selection's editable fields. Restore a removed panel from **View → Properties**. Drag its divider to resize it. The header shows the drawing units and either the object number or selection count.

Edit one field at a time. Numeric fields accept the same [expressions](scripts.md#variables-and-expressions) and variables as the command bar. The green preview and related measurements update as you type. **Enter** or **Apply** commits one undo step. **Esc** in the field or **Cancel** discards it. Editing another field or changing selection discards an unfinished preview. Only applied edits are saved.

Select multiple objects to edit their shared properties. **Mixed** means the values differ. An edit applies to every selected object together. If any object is on a locked or hidden layer or the result would be invalid, nothing changes. The layer picker lists visible, unlocked destinations. Color, line type and line weight come from the layer.

Use `SET property value` on the selection in the command bar, a script or MCP. Hover a field to see its command key. Use drawing units for distances and degrees for angles.

| Selection | Property keys | Effect |
| --- | --- | --- |
| All types | `LAYER` | Move to a layer by name. Quote names containing spaces. |
| Line, aligned dimension | `STARTX`, `STARTY`, `ENDX`, `ENDY`, `LENGTH`, `ANGLE` | Length and angle move the end while keeping the start fixed. Dimensions also support `OFFSET`. |
| Horizontal, vertical or rotated dimension | `STARTX`, `STARTY`, `ENDX`, `ENDY`, `LENGTH`, `OFFSET` | Length moves the second point along the measurement axis. Offset moves the dimension line while keeping both reference points fixed. |
| Radius or diameter dimension | `CENTERX`, `CENTERY`, `LABELX`, `LABELY`, `ANGLE`, and either `RADIUS` or `DIAMETER` | Move the center and label together, reposition the label, rotate the leader or edit the annotation's measurement. |
| Angular dimension | `VERTEXX`, `VERTEXY`, `RADIUS`, `STARTANGLE`, `ANGLE` | Move the vertex and rays together, resize the arc, rotate the annotation or change the counterclockwise sweep in degrees. |
| Elliptical arc | `CENTERX`, `CENTERY`, `RADIUSX`, `RADIUSY`, `ANGLE`, `STARTANGLE`, `SWEEP` | Edit the ellipse and the local start and signed sweep in degrees. |
| Ellipse | `CENTERX`, `CENTERY`, `RADIUSX`, `RADIUSY`, `ANGLE` | The angle sets the direction of the first radius. |
| Circle | `CENTERX`, `CENTERY`, `RADIUS`, `DIAMETER` | Keep the radius grip on the rim. |
| Arc | `CENTERX`, `CENTERY`, `RADIUS`, `STARTANGLE`, `SWEEP` | Positive sweeps go counterclockwise. Use a nonzero sweep of less than 360° in magnitude. |
| Rectangle | `ORIGINX`, `ORIGINY`, `WIDTH`, `HEIGHT`, `ANGLE` | Resize or rotate about the first stored corner, preserving mirrored orientation. |
| Bézier | `V1X`, `V1Y`, `V2X`, `V2Y`, … | V1 and V4 are the first two anchors. V2 and V3 are their control handles. Each additional span adds two handles and one anchor. |
| Polyline or spline | `V1X`, `V1Y`, `V2X`, `V2Y`, … | Use the vertex arrows in the panel. The repeated closing point follows vertex 1. |
| Text | `INSERTIONX`, `INSERTIONY`, `ALIGNMENT`, `HEIGHT`, `ROTATION`, `TEXT` | Use `SET ALIGNMENT Middle Center` to center text around its insertion point. Use `SET TEXT "Front view"` for a multiword label. |

For example, run these lines in a blank drawing. The script commits as a single transaction and leaves the circle selected.

```text
LET pitch = 30
CIRCLE Rim = 0,0 50
SELECT Rim
SET RADIUS pitch * 3
INSPECT Rim
```
