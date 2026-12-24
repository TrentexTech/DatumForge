# Architecture

DatumForge uses a small layered architecture so UI evolution does not define the file format.

## Dependency direction

```text
DatumForge.App ───────────────┐
       │                      │
       ▼                      ▼
DatumForge.Infrastructure → DatumForge.Core

DatumForge.Tests → App + Core + Infrastructure
```

`Core` contains drawing entities, layers, layouts, project settings, geometry hit testing, transform math, the per-drawing edit journal, and the policy used when a drawing is opened outside its project. It has no UI or storage dependencies.

`Infrastructure` serializes versioned JSON documents, resolves drawing references only inside the project root, writes through a temporary file before replacement, and snapshots the previous revision before each save. It also owns the separate per-user settings store used for preferences, window state, and recent-file lists.

`App` uses MVVM for workspace state. The partial classes below group related code while keeping the same control and view model for Avalonia bindings.

## Finding editing code

| Area | Files in `src/DatumForge.App` |
| --- | --- |
| Pointer and keyboard events, navigation, snapping | `Controls/DrawingViewport.cs` |
| Point entry, entity creation and transform requests | `DrawingViewport.Construction.cs` |
| Click, window and crossing selection | `DrawingViewport.Selection.cs` |
| Typed measurements and cursor feedback | `DrawingViewport.Distance.cs`, `DrawingViewport.Fields.cs`, `DrawingViewport.Rectangle.cs`, `DrawingViewport.Feedback.cs` |
| Preview and entity rendering | `DrawingViewport.Rendering.cs`, `DrawingViewport.Clipping.cs`, `ViewportClip.cs` |
| Project tabs, recent files and saving | `ViewModels/MainViewModel.cs`, `WorkspaceTabs.cs` |
| Tool commands, selection and edit history | `MainViewModel.Editing.cs` |
| Drawing aids and viewport layout | `MainViewModel.DrawingAids.cs`, `MainViewModel.ViewportModules.cs`, `LayerItemViewModel.cs` |

Mouse picks and typed coordinates both reach `ProcessInputPoint`. The viewport adds completed entities to the drawing and raises `EntityCreated`. The view model records the addition in the core edit journal. Transform requests go through that journal before the viewport redraws.

Rendering uses screen coordinates for clipping. Preview and finished geometry share the same stroke helpers. The viewport creates pens from the current layers once per frame so edits to a layer appear on the next redraw.

## Spatial queries

For drawings with at least 128 entities, each viewport shares one `DrawingSpatialIndex` across rendering, snapping, pointer hit tests and selection windows. Smaller drawings use direct scans. The index lives in memory and uses a packed R-tree of world-coordinate bounds. Pan and zoom change the query rectangle. Rendering expands bounds for strokes and labels, while arc centers have separate entries for center snaps when they lie outside the sweep bounds.

Queries return candidates in drawing order. The original geometry checks still decide which strokes, snaps and selections qualify. A polyline has one entry for the whole entity, so a long polyline that overlaps the query still needs segment checks.

The edit journal tracks geometry changes separately from the saved revision. Small additions and copies are searched alongside the tree until the next rebuild. Other edits, undo and redo trigger a lazy rebuild. Code that modifies geometry directly must advance the viewport's `RevisionToken` or call `Invalidate()` on a standalone index. Layer visibility is checked against the current drawing.

## Important boundaries

- A project owns layout configuration—including viewport module order, presence, and sizes—and relative drawing references.
- A drawing owns geometry and layers and records its associated project ID.
- Opening a drawing alone never silently claims or rewrites project context.
- File-format changes require compatibility tests and documentation.
- History snapshots are recovery aids, not source control and not a substitute for backups.
- User settings never become part of a portable project; malformed settings are preserved separately before defaults are restored.
