# User data

DatumForge keeps application-wide state separate from project and drawing files. The app creates a `DatumForge` directory below the operating system's per-user local application-data folder and writes `settings.json` there.

On Windows the default location is:

```text
%LOCALAPPDATA%\DatumForge\settings.json
```

The settings document is versioned JSON and currently stores:

- the selected application theme, arc point order and recent-item limit.
- interface and command font families and sizes, plus the default lettering family and label height for new drawings.
- the last normal window size, maximized state and whether the ribbon is collapsed.
- remappable keyboard shortcut assignments.
- recently opened projects and standalone drawings, including their paths, display names, and last-opened timestamps.
- paths to [drawing templates](editing.md#drawing-templates) and the default selection. Save as template suggests the `Templates` subfolder of the user data directory. Back up the template files separately from settings.
- per-project, per-layout viewport pan and zoom positions.

Open **Settings** from the title bar. **Save** keeps your shortcut, workspace and typography preferences for later sessions. **Cancel** discards pending preference changes.

- **Shortcuts** opens first. Press **Ctrl+F** to search by command or key combination, or filter by category. Click an assignment and press the new keys. **Delete** or **Backspace** clears it and **Esc** cancels capture. Conflicting assignments are highlighted even when one command is filtered out. Use the reset arrow beside an edited shortcut to restore its default, or **Reset all** to restore every shortcut.
- **Workspace** lets you preview the **Dark** or **Light** color theme across the application. Dark is the default. **Save** keeps the theme for future sessions. **Cancel**, **Esc** or closing Settings restores the previous theme. The drawing canvas retains its layout background and layer colors.
- **Workspace** also sets the same three-point arc order as the Insert ribbon. You can keep 1 to 50 entries in each recent list. Saving a lower limit removes older entries from the lists and leaves the files on disk.
- [**Typography**](editing.md#typography) previews bundled and installed fonts. Each reset arrow restores one row. The drawing default applies when you create a drawing. Opening a saved drawing uses the family recorded in that file.
- [**MCP**](mcp.md) starts or stops local access immediately. Closing Settings or cancelling preference changes leaves an active session running. Choose **Stop access** or exit DatumForge to revoke access. Edit and save permissions apply only to the session.
- **Licenses** lets you search the [bundled licenses](../licenses/README.md), read or copy their text offline and open additional notices where available.
- **About** shows the version, runtime, license and local data folder. Select text to copy a path or version.

Settings are written through a temporary file and then atomically replaced. If the file is malformed or uses an unsupported newer format, DatumForge preserves it as `settings.invalid-<timestamp>.json` and starts with safe defaults.

Project files and [project history](file-formats.md#project-history) stay together in the project folder. Review previous revisions before sharing the folder.

## Temporary drawings

Use **Settings → Workspace → Recovery and history** to adjust the recovery interval (5–3600 seconds), automatic history count (1–10000) and storage per document (1–102400 MiB). Changes take effect when you save settings. [History cleanup](file-formats.md#project-history) runs on subsequent document saves and excludes named checkpoints.

Every 30 seconds, DatumForge checks for edits to untitled drawings, saved drawings and projects. It writes changed work to the `Temp` folder next to `settings.json` (on Windows, `%LOCALAPPDATA%\DatumForge\Temp`). Each project copy includes the manifest, layouts and loaded drawings, including new ones. These private files contain paths and drawing data. They stay out of **Recent files**.

After an unexpected exit, **Document Recovery** lists copies by time. Choose a copy and preview its drawings. **Restore** opens unsaved work. If the original is missing or its saved revision changed, use **Save as copy**. For a project, choose a new name and DatumForge creates a matching folder beside the selected path. **Discard** asks for confirmation. **Later** keeps unresolved copies for the next launch.

Changes since the last completed copy can be lost. Other running instances keep their copies locked. Unreadable copies stay on disk. A successful save or explicit discard removes the corresponding recovery file.
