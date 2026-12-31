# Local MCP access

Use a Model Context Protocol (MCP) client to inspect or edit drawings in a running DatumForge desktop. The desktop starts with access off. No connector is installed or configured automatically.

## Connect

1. Close any drawings you do not want the client to read. Open **Settings** in the title bar and choose **MCP**.
2. Leave both checkboxes clear for read-only access. Enable **Allow edits, view changes and undo** or **Allow saving drawings and whole projects** separately as needed.
3. Choose **Start local access**. The session status changes to **Waiting for a local client**.
4. Choose **Copy JSON** and paste the launch settings into your client's MCP configuration. If it already has an `mcpServers` object, merge only the `datumforge` entry. For clients with separate fields, use the displayed command and argument list with the [stdio transport](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports).
5. Close Settings, start or reconnect the client and try `drawing.list` with no arguments. Reopen **Settings → MCP** to see the connection status. Tool calls require desktop dialogs to be closed.

**Copy JSON** uses the full path of the running executable. A [Windows CI package](../README.md#windows-builds) includes the seven-character commit in the filename. The example below uses `a23fcee`. Use the path and filename from your installation.

```json
{
  "mcpServers": {
    "datumforge": {
      "command": "C:\\Apps\\DatumForge\\DatumForge-a23fcee-win-x64.exe",
      "args": ["--mcp-stdio"]
    }
  }
}
```

Start and stop take effect immediately. Closing Settings leaves an active session running. Choose **Settings → MCP → Stop access** to disconnect, revoke the grant and reset the checkboxes. Exiting DatumForge also stops access. To change permissions, stop access, select the new permissions, start access and reconnect. A disconnected client can reconnect while access remains enabled.

## What access permits

The grant applies to local processes under your account. One client at a time can connect to an enabled installation. Any client with that access can read open drawing data, including hidden layers, annotations, selected entities and rendered viewport images. Check where your client sends data. Treat drawing text as untrusted content.

Edit access allows creation, selection changes, transformations, erasure, scripts and changes to existing history. Undo can reverse work done manually before a client connected. Saving is an independent permission. Saving a project drawing writes the **entire project**, including other drawings. For a first standalone save, choose the path in the desktop dialog or cancel. There is no client tool to supply a filesystem path, open arbitrary files or run shell commands.

The desktop and client communicate through a local pipe. On Windows the pipe grants the current user access and explicitly denies network logons as recommended in [Microsoft's named pipe documentation](https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipes). Before forwarding data, the relay verifies that the individual user owns the pipe and that both processes have the same elevation. A group owner such as Administrators is rejected. Other platforms use the [current-user-only pipe option](https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions?view=net-10.0).

## Tools

Results include JSON text and structured data, except for the PNG image returned by `viewport.capture`. Drawing IDs and entity IDs are UUIDs. Use `drawing.list` to identify the active drawing. Query filters are optional. Entity numbers such as `#001` follow drawing order and can change after deletion.

| Read tool | Arguments and result |
| --- | --- |
| `drawing.list` | List open drawings, the active tab and current edit and save permissions. |
| `drawing.inspect` | With no arguments, get drawing metadata, layers, active layer ID, selection count, zoom, pan, undo/redo availability and a summary of each view. With `command`, get the result of one `INSPECT`, `MEASURE`, `FIND`, `CHECK` or `VALIDATE` query instead. |
| `entity.query` | Filter by `entityId`, `kind` or `layer` name. Results include object numbers, owning `viewId` when present and stored geometry. |
| `selection.get` | Read the current selection in drawing order. |
| `geometry.intersect` | Supply `first` and `second` as curve expressions such as `#001` and `XAXIS`. Supply `side` for two solutions using `LEFT`, `RIGHT`, `TOP` or `BOTTOM`. |
| `viewport.capture` | Get a PNG of the active drawing viewport, up to 1600 × 1000 pixels. |

The default `drawing.inspect` response includes `canUndo` and `canRedo` flags. It omits individual history entries and full layout settings. Each view summary includes its ID, name, scale, origin, rotation, visibility and member count. For a report on a single object, pass `{"command": "INSPECT #001"}` and read `drawingId`, `message` and `report`.

For entity and selection queries, `offset` starts at zero and `limit` defaults to 50. Request 1–100 objects at a time. Increase the offset when `hasMore` is true.

| Edit tool | Arguments and result |
| --- | --- |
| `drawing.create` | Create and activate an untitled standalone drawing. Returns its `drawingId`. |
| `drawing.activate` | Switch to a unique open `drawingId`. |
| `entity.create` | Supply `drawingId` and one complete drawing `command`, such as `LINE 0,0 30,40`, [`ELLIPSE 0,0 40 20 30`](editing.md#ellipse) or [`EA 0,0 40 20 0 180`](editing.md#elliptical-arc). [`BZ 0,0 0,40 60,40 60,0`](editing.md#bézier) creates a cubic Bézier curve from a start point, two handles and an endpoint. [`SPLINE 0,0 20,30 50,10`](editing.md#spline) creates a smooth curve through three fit points. Append `CLOSE` for a closed curve. [`POLYGON 6 0,0 40`](editing.md#polygon) creates a regular hexagon. The returned entity kind is `Polyline`. [Linear dimensions](editing.md#linear-dimensions) take two points and an optional placement or offset. [Radius and diameter dimensions](editing.md#radius-and-diameter-dimensions) take a curve number and optional label point, such as `DRA #001 30,40` or `DDI #002`. [Angular dimensions](editing.md#angular-dimensions) take two lines or three points and an optional arc placement point or radius, such as `DAN #001 #002 30,10` or `DAN3 10,0 0,0 0,10 5`. |
| `entity.modify` | Supply `drawingId`, `entityId` and one transform, [split](editing.md#split), [trim](editing.md#trim), [extend](editing.md#extend), [offset](editing.md#offset), [explode](editing.md#join-and-explode), erase or [property command](editing.md#entity-properties), such as `MOVE @10,0`, `SPLIT 5,0` or `SET RADIUS 25 * 3`. The selection changes. |
| `layer.create` | Supply `drawingId` and `name`, with optional `color`, `weight` in millimeters and `lineType`. Makes the layer current. |
| `script.execute` | Supply `drawingId` and a multiline `script`. A successful edit takes one undo step. A failure reports the line and rolls back the transaction. |
| `viewport.fit` | Fit visible objects in the active `drawingId` to the viewport within the desktop zoom range. |
| `history.undo`, `history.redo` | Step through the active `drawingId`'s desktop history. |

For `SPLIT`, supply one point for an open path or two for a closed path. Both pieces remain in the drawing. Query the drawing again for the new ID and updated object numbers.

For [`TRIM`](editing.md#trim), pass the target ID as `entityId` and pick a point on the portion to remove, for example `TRIM 10,0`. Use `TRIM 10,0 BY #002 #003` to restrict the cutting edges. Trimming a middle portion can insert a new entity immediately after the target. Refresh object numbers before the next edit.

For [`EXTEND`](editing.md#extend), pass the line, arc or open polyline ID as `entityId`. Use `EXTEND START` or `EXTEND END` to reach the nearest visible boundary in that direction. Use `EXTEND END TO #002 #003` to limit the search to two objects. The target keeps its ID and drawing number.

For [Stretch](editing.md#stretch), pass `STRETCH 39,-1 41,21 @10,0` to `entity.modify` to move the chosen object's vertices inside the box 10 units to the right. To stretch connected geometry together, use `script.execute` with `SELECT ALL` followed by the same command.

For [Array](editing.md#array), pass an object ID to `entity.modify` with `ARRAY LINEAR 4 @20,0`, `ARRAY RECTANGULAR 4 3 20 10` or `ARRAY CIRCULAR 6 0,0`. Counts include the source. For multiple objects, use `script.execute` with a selection followed by the array command.

For [`OFFSET`](editing.md#offset), pass the source ID as `entityId` to `entity.modify`. For example, `OFFSET 5 20,1` appends a copy 5 units away on the side indicated by `20,1`. The source keeps its ID and the copy receives a new ID on the same layer.

For [`FILLET`](editing.md#fillet), use `script.execute`. Use `FILLET #001 5 40,30` to round the vertex nearest `40,30` on a rectangle or polyline. Use `FILLET #001 #002 5 1,1` to join two lines in the corner containing `1,1`. Both examples add a separate tangent arc of radius 5. A single undo restores the original geometry.

For [`CHAMFER`](editing.md#chamfer), use `script.execute`. Use `CHAMFER #001 5 40,30` to bevel the nearest rectangle or polyline vertex in place. Use `CHAMFER #001 #002 5x3 1,1` to trim or extend two lines and join them with a separate bevel line.

For [Join and Explode](editing.md#join-and-explode), use `script.execute` with commands such as `JOIN #001 #003 #002` or `EXPLODE #001 #002`. For one polyline, spline, Bézier curve, rectangle, circle, arc or ellipse, `entity.modify` also accepts `EXPLODE` with the source ID in `entityId`. Omit object references from the command in this form. See [Edit compatibility](editing.md#edit-compatibility) for conversions between curves, lines and polylines.

The save permission adds `drawing.save`, which takes the active `drawingId`. Apply or cancel property previews, finish pending commands, close dialogs and wait for saves to finish before changing drawings. If you switch tabs, refresh the active ID before continuing.

## Example construction

With editing enabled, call `drawing.create`. Use the returned ID in a `script.execute` request with the following arguments.

```json
{
  "drawingId": "00000000-0000-0000-0000-000000000000",
  "script": "CIRCLE Rim = 0,0 5\nPL Square = 5,0 0,5 -5,0 0,-5 CLOSE\nCHECK CLOSED Square\nCHECK EQUAL_LENGTH Square\nCHECK ON_CIRCLE Square Rim\nVALIDATE"
}
```

Call `viewport.fit` with the same ID, then `viewport.capture` with no arguments. Use `history.undo` to remove the construction. For a longer example, pass the text of [regular-pentagon.dfscript](../samples/regular-pentagon.dfscript) to `script.execute` in a blank drawing.

Each script has its own names. Keep related construction commands in one script and use entity IDs or current object numbers for subsequent requests. Scripts accept up to 262,144 characters. See the [editing guide](editing.md#drawing-scripts) for syntax and transaction rules.

## Connection troubleshooting

- Check the client's standard error log for the failed step, exception type and error code. A timeout means the relay could not connect within three seconds. If Windows identity verification fails, the relay exits before forwarding any data.
- Start the desktop and enable access before launching the client. The stdio process waits up to three seconds for a listener. It exits when the client or desktop disconnects.
- Use the same user account, Windows elevation level and installation directory on both sides. Refresh the configuration after moving or renaming the application.
- Close an existing client before connecting another. Enable access in only one window per installation.
- Restore a viewer module before fitting or capturing a drawing. A drawing with no visible objects cannot be fitted.
