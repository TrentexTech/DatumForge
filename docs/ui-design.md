# DatumForge UI design

Keep the drawing visible, make the current tool and selection easy to find, and give the next action a predictable place. Use compact controls around the canvas and more space for decisions in forms.

Use this guide when adding or revising Avalonia UI. The illustration shows the intended design. The [implementation notes](#implementation-notes) link to the shared styles.

![Dark and Light examples of a compact layer list and a form. Walls is current, Add layer is an ordinary action, and Apply is the primary action.](ui-design.svg)

**Walls** stays highlighted until the current layer changes. **Add layer** fires once and returns to neutral. **Apply** commits an edit. Use these three treatments consistently for persistent state, ordinary actions and the primary action.

## Choose the surface

| What the user needs | Where it belongs | Layout |
| --- | --- | --- |
| Start a command | Ribbon | Group related verbs. Center each icon over a short label. Keep the active topic underlined. |
| Pick an action or variant | Menu or context menu | Group related actions. Align shortcuts on the right and mark the current choice with a vertical [StateMark](#statemark). |
| See or change a persistent drawing mode | Status bar, also available on the ribbon | Show the current state in both places. A split button toggles on the main face and opens options on the arrow. |
| Inspect or edit while drawing | Docked module | One header with module actions, a scrolling body and a stable footer for pending edits. Keep labels and values aligned across rows. |
| Adjust one nearby setting | Anchored flyout | Short heading, related choices, then custom input if needed. Return focus to the previous task on dismissal. |
| Type exact input or run a script | Command bar or Script panel | Keep the editor near the drawing. Show the target and feedback without hiding the command. |
| Finish a task that needs a decision | Dialog | Heading, fields or consequences, feedback, then a right-aligned action row. |
| Change preferences or start work | Settings or Welcome | Use form spacing. Group related options under headings. On Welcome, prioritize opening, creating and returning to drawings. |

Use the **same control roles at two densities**. A Properties field and a dialog field have the same colors, focus cue and validation. Their height and surrounding space differ. Keep whole panels flat. Use a bordered group for a distinct choice, preview or summary. Separate ordinary rows with space or a single divider.

## Measurements

Use Avalonia device-independent units. These are starting sizes for single-line content. Let controls grow for wrapped text, larger fonts and longer labels.

| Measure | Compact workspace | Forms and Settings |
| --- | --- | --- |
| Text button or input, minimum height | 30 | 36 |
| Horizontal button padding | 12 | 14 |
| Related rows | 6 | 8 |
| Between sections | 12 | 16 |
| Content inset | 12 inside a module or flyout | 24 around a page, 20 × 16 around prompt content, 16 inside a group |

- Keep 4 between an icon and its label, 6 between a form label and its field, and 8 between footer buttons.
- Use a 1-unit border with radius 5 on standalone controls and 7 on flyouts and form groups. Modal frames use a 2-unit border and radius 8, with a matching inner clip of 6. Docked edges are square. Joined controls share one seam and round only the outside corners.
- Preserve the specialized sizes in the shared styles. Ribbon commands are 62 high with a 24-unit icon, ribbon tabs are 31 high and module headers are 32 high. Avoid shrinking click targets to fit more commands.

### Typography

Use the [shared type resources](../src/DatumForge.App/App.axaml). Use `DfUiFont` (Inter) for interface text. Apply the `command-source` class to the command line, history entries and script editor to use `DfCommandFont` (bundled JetBrains Mono Regular). Keep `DfCodeFont` for configuration text and aligned coordinate readouts. Inherit the body defaults where possible.

Use dynamic resources for `DfUiFont`, `DfCommandFont` and their sizes so open controls follow saved preferences. The [font resolver](../src/DatumForge.App/AppFonts.cs) prefers bundled families over installed copies with the same name. The interface size scales the hierarchy below from a base of 13. Commands use an independent `DfCommandSize`. Drawing text, dimensions and leaders use `DrawingTextMetrics` for the document's own family. Keep desktop and headless builders on `WithDatumForgeFonts()` so measurement and rendering resolve the same faces.

| Role | Resource | Size and weight |
| --- | --- | --- |
| Page title | `DfTitleSize` | 20 semibold |
| Dialog, object or flyout title | `DfHeadingSize` | 16 semibold |
| Body, input and button | `DfBodySize` | 13 regular, semibold for form labels |
| Properties label, metadata and feedback | `DfDetailSize` | 12 regular |
| Ribbon command label | `DfCompactSize` | 11 regular |
| Short section caption | `DfCaptionSize` | 10 semibold, uppercase with `DfCaptionSpacing` (0.8) |

Use sentence case for actions and field labels. Name the result, such as **Create drawing** or **Move to layer**. Keep the same name across menus, shortcuts and tooltips. Put units beside the quantity, as in **Line weight (mm)**. Show full names and paths on demand when trimmed. Wrap errors and consequences.

### Icons

**Prefer vector icons over character icons.** Use the shared `Path.compact-icon` and `Path.ribbon-icon` styles in [App.axaml](../src/DatumForge.App/App.axaml). Reuse the named geometry for repeated actions, as [Properties](../src/DatumForge.App/Controls/EntityPropertiesPanel.axaml) does with `DfChevronLeft` and `DfChevronRight`. Keep symbols that belong to the text, such as the degree sign in `45°`, as text.

Keep status indicators separate from labels that can be trimmed. The [drawing tab](../src/DatumForge.App/Views/MainWindow.axaml) shows `DfUnsaved` beside the drawing name and spells out “unsaved changes” in the tooltip and accessible name.

Draw simple outlines with round caps and joins. Use a 16-unit icon with a 1.5-unit stroke for compact actions and the shared 1.6-unit stroke for ribbon icons. Center within the button independently of label width. Bind strokes to the control foreground so state changes reach the icon. Give icon-only actions a [tooltip](#tooltips) and an independent accessible name via `AutomationProperties.Name`.

## Color and state

Check normal text at 4.5:1 or higher against its background in both themes. Aim for at least 3:1 for focus, selection outlines and edges needed to identify controls. Test combined states such as selected hover and check the least prominent label on each surface.

Use [ThemeBrushes.axaml](../src/DatumForge.App/ThemeBrushes.axaml) through `DynamicResource`. Dark uses charcoal surfaces and Light uses warm paper tones. The meaning of green stays the same in both. Choose a brush by **what the control means**.

| Role | Brush and behavior |
| --- | --- |
| Window, surrounding bars, panel body, header | `DfWindow`, `DfChrome`, `DfPanel`, `DfHeader` respectively. Use `DfDivider` between regions. |
| Main text, labels, supporting text | `DfText`, `DfLabel`, `DfSecondary`. Reserve `DfMuted` and `DfCaption` for context. |
| Ordinary action or input | `DfControl` with `DfBorder` for buttons. `DfInput` with `DfStrongBorder` for editable fields. Inline icon actions can rest on transparent backgrounds. |
| Current, selected or on | `DfSelected`, `DfSelectedBorder` and `DfAccentText`. Add a [StateMark](#statemark), changed glyph or explicit state label. Use `DfAccent` for StateMarks and the ribbon underline. |
| Hover and press | `DfHover` for ordinary hover, `DfSelectedHover` for selected hover. Give press immediate feedback and restore the underlying state on release. |
| Keyboard focus | Keep a visible focus outline, using `DfFocus` for custom outlines. It must remain distinct on selected and invalid controls. |
| Primary action | Solid `DfPrimary` through `Button.primary`. Choose at most one per task. |
| Warning or error | `DfWarning` for caution, `DfError` for a problem requiring correction. Pair with text. Use the matching surface and border for a grouped message. |
| Disabled or read-only | Disabled controls retain a legible label and lose hover and press feedback. Keep read-only values legible and selectable when useful. |

The theme owns UI around the drawing, including coordinate overlays. Layouts and layers own the drawing background, geometry and swatches. Keep CAD feedback such as grips, snap symbols and trim previews recognizable against the drawing. A Light theme preview must leave the drawing intact. See [theme behavior](user-data.md).

## Buttons

Use the shared roles in [ButtonStyles.axaml](../src/DatumForge.App/ButtonStyles.axaml). Choose density and purpose independently. The same rules apply to controls created in C#.

| Purpose | Compact workspace | Forms, Settings and Welcome |
| --- | --- | --- |
| Ordinary action | Plain `Button` | `Classes="action"` |
| Main action | `Classes="primary"` | `Classes="action primary"` |
| Low-emphasis action | `Classes="quiet"` | `Classes="action quiet"` |
| Icon only | `Classes="compact-action"` | Use `compact-action quiet` for an inline clear or reset icon. |
| Destructive confirmation | Open a dialog. | `Classes="action danger"` with an explicit verb and no Enter default. |

- Keep add buttons and **Move to layer** neutral. Use `ToggleButton` for an on/off mode.
- Use `CheckBox.option` for an independent two-state setting such as **One undo step**. Use `RadioButton.option` for compact, mutually exclusive choices such as hatch patterns.
- Join a `split` face to an `expand` options button. Give each a separate command, accessible name and tooltip. Bind the arrow's `active` class to the same mode as the toggle.
- Use `StackPanel.actions` for a right-aligned form footer. Give each child the `action` class. See [Unsaved changes](../src/DatumForge.App/Views/UnsavedChangesDialog.axaml) for the separate Discard action.
- Let the shared theme handle hover, press, keyboard focus and disabled appearance. Keep local color and padding overrides off ordinary buttons. For a fixed palette or preset grid, size the cells together so the values fit.

### StateMark

`StateMark` is the short accent line that identifies a persistent selection even when the surface color is hard to distinguish. For buttons, use the named `Border` in the shared `DfButton` template in [ButtonStyles.axaml](../src/DatumForge.App/ButtonStyles.axaml). The mark overlays the content and ignores pointer input. Showing it must leave the label and hit area in place.

| Control | When to show the mark |
| --- | --- |
| `ToggleButton` | While a mode such as **Grid** is checked. On a split button, mark only the main face. |
| `Button.preset.current` | While the preset or filter is current, such as **Projects** in Recent files. |
| `Button.ribbon-command.current` | While the tool is active. Bind `current` to the tool as described in [Ribbon](#ribbon) and use [RibbonStyles.axaml](../src/DatumForge.App/RibbonStyles.axaml). |
| `RadioButton.choice` | On the selected card in each group. Choose the [mark orientation](#selection-cards) from the arrangement of the cards. |
| `RadioButton.choice.tab` | On the checked section of a dialog. Use `Classes="choice tab"` and a shared `GroupName` as in [Sheet output](../src/DatumForge.App/Views/SheetOutputDialog.axaml). Keep labels centered with standard button padding. |
| [Layers panel](../src/DatumForge.App/Controls/LayersPanel.axaml) | Mark the current drawing layer on the full row. When no layer is editable, show no mark. |
| `MenuItem` | Mark the checked choice at the left edge. Use a fixed length for [compact menu rows](#menus-and-context-menus) and an adaptive length for diagram rows. |

- **Compact buttons and dialog tabs** — Center a fixed 14 × 2 line horizontally, 3 units above the bottom edge. All marks use `DfAccent` and a corner radius of 1.
- **Left-aligned rows** — Use `ToggleButton.option-row` for choices such as **Endpoint** in Snapping aids. The same mark becomes a 3 × 16 vertical line, centered vertically and inset 4 units from the left.
- **Interaction** — Keep the mark visible during hover and press while the selection holds. Hover, press and keyboard focus alone never show it. Keep the focus outline distinct.

Use the existing glyph for layer visibility, lock and collapse. Reserve checkmarks for checkboxes. Keep the dot on `RadioButton.option`. Workspace tabs and ribbon topics follow their own [tab styles](#tabs).

#### Selection cards

Use cards for mutually exclusive choices with a preview or description. Let the content use the full space inside the padding. The selected card gets a single adaptive StateMark with no checkmark column. Choose the orientation for the whole group, independent of text alignment.

| Arrangement | Classes | Placement and length | Examples |
| --- | --- | --- | --- |
| Side by side or in a grid | `choice` | Center a 2-unit underline 3 units above the bottom. Use 25% of the card width, limited to 14–64 units. | [Color theme and arc point order](../src/DatumForge.App/Views/SettingsWindow.axaml), [hole types](../src/DatumForge.App/Views/HoleFeaturesDialog.axaml) |
| Stacked in one column | `choice stacked` | Center a 3-unit vertical line along the left edge, inset 4 units. Use 35% of the card height, limited to 16–40 units. | [Project and standalone drawings](../src/DatumForge.App/Views/NewDrawingDialog.axaml) |

The shared style binds the length to the card's current bounds through [CardStateMark](../src/DatumForge.App/Controls/CardStateMark.cs). Leave compact controls at their fixed sizes.

## Input fields

[InputStyles.axaml](../src/DatumForge.App/InputStyles.axaml) styles the native Avalonia editors and pickers. Use their built-in selection, caret, clipboard, scrolling and keyboard behavior. Keep per-view sizing for layout constraints such as the height of the Script editor.

| Purpose | Use |
| --- | --- |
| Workspace, Properties or flyout | Plain `TextBox` or `ComboBox`, minimum height 30 and padding 8 × 4. |
| Dialog or Settings | Add `form` for minimum height 36 and padding 10 × 6. Put a `TextBlock.field-label` 6 units above a stacked field. |
| Multiple lines | Add `multiline` for top alignment, line breaks and vertical scrolling. Allow the command bar to grow up to its limit. |
| Source or configuration | Add `code` for monospace text. Keep reports and configuration selectable with `IsReadOnly`. |
| List of visible choices | Use `ListBox.field` for a field such as line type. Keep navigation lists and drawing tabs separate. |
| Bounded range | Use a `Slider` with a visible current value and keyboard steps that match the allowed increment. |

- Give every field an accessible name. Keep the label visible when the placeholder disappears. Show a mixed value with a placeholder so editing starts with an empty value.
- Clicking a label or empty space releases field focus without applying or discarding a draft. In the workspace, return focus to the visible drawing canvas so numeric entry can continue without placing a point. Keep focus inside an open dialog or flyout.
- Use `DfInput` and `DfStrongBorder` at rest. Focus uses a 2-unit `DfFocus` outline on text boxes and dropdowns without moving the text. Keep disabled values legible. Use `DfPanel` for read-only values.
- Bind `controls:Field.Error` and a nearby `TextBlock.field-error` to the same correction. [Field](../src/DatumForge.App/Controls/Field.cs) exposes it as accessible help and marks only the affected control. Keep the error surface visible under the focus outline. Clear the message when corrected or cancelled.
- Preserve the entered value on failure. Select the failing line in a script. Keep long feedback readable without pushing the editor or its actions offscreen.

## Title and status bars

Use [BarStyles.axaml](../src/DatumForge.App/BarStyles.axaml) for the 36-unit title bar, command bar and status bar. Keep native window roles and show the action available in the current window state. Reserve space for window controls before trimming the title.

Keep layouts on the left, the current tool and feedback together in the center, and drawing aids on the right. Trim long messages on one line and expose the full text above the bar. Keep status updates from moving the drawing.

## Ribbon

Use the same commands and groups in pinned and floating mode. [RibbonStyles.axaml](../src/DatumForge.App/RibbonStyles.axaml) defines the surfaces, groups and current tool. [MainWindow](../src/DatumForge.App/Views/MainWindow.axaml) groups commands under **File**, **Insert**, **Modify**, **Annotate**, **Drafting** and **View**.

- Use one horizontal `ribbon-page` per topic. Put related actions in a `HeaderedContentControl.ribbon-group` with an uppercase caption and a horizontal row of commands. Place a single `ribbon-divider` between groups. Leave 12 units at the outer edges.
- Use `ribbon-command` with a centered 24-unit `ribbon-icon` above an 11-unit `ribbon-command-label`. Leave 4 units between them. Use a minimum width so a longer label can expand the command. Keep the 62-unit command height and align the captions below.
- Bind the `current` class to the active tool. Keep its underline visible during hover and press. Match the options arrow to its main face. Commands that run once, such as opening a drawing, return to neutral.
- Use the same toggle, options and state as the status bar for Grid and Snapping aids. Opening the arrow must leave the mode unchanged. Keep a floating group open until its menu closes.
- Keep topics visible when collapsed. Float the selected page over the workspace without moving the drawing. Dismiss on Esc or an outside click, consume the click and restore drawing focus. Check all five topics at the minimum window width.

## Tabs

Use [WorkspaceTabStrip](../src/DatumForge.App/Controls/WorkspaceTabStrip.cs) for project, drawing and layout tabs. [TabStyles.axaml](../src/DatumForge.App/TabStyles.axaml) defines their appearance and the ribbon topic styles.

- Use `Classes="tabs projects"`, `tabs drawings` or `tabs layouts`. Give the strip an accessible name. Keep the tabs in a single row with 4 units between items, 12 units of horizontal padding and a minimum height of 30.
- Mark the current item with a selected surface and a short underline. Keep the underline during hover and press. Draw the focus outline inside the tab so it remains visible at the edge of the row.
- Use `TextBlock.tab-label` for the name. Trim only the label. Keep the unsaved mark, project warning and close action visible separately. Expose the full name and unsaved state to keyboard and pointer users. Name the item that a close action affects.
- Keep the selected tab in view and show only complete tabs. When the row overflows, list only hidden tabs in the drop-down, in tab order. Choosing one reveals and activates it. Left and Right on a workspace tab change the selection.
- Use `Button.ribbon-tab` for ribbon topics. Keep the 31-unit height and full-width active underline. Left, Right, Home and End move focus. Enter or Space activates the focused topic.

## Panels

[PanelStyles.axaml](../src/DatumForge.App/PanelStyles.axaml) defines the workspace surfaces and text styles. Use [ViewportModuleView](../src/DatumForge.App/Controls/ViewportModuleView.axaml) for docked modules. The module owns one 32-unit `panel-header` with its title and actions. Put the object name or a section caption first in the body. Avoid repeating the module title.

- Use `Border.panel-body` for a flat, square-edged surface. Use `Border.panel` for an inset summary or group such as the sample drawing on Welcome. Use `panel-rule` to separate sections when spacing alone is insufficient.
- Use `ScrollViewer.panel-scroll` with `StackPanel.panel-sections` for 12-unit insets and section spacing. Use `panel-rows` for 6-unit gaps within a section. Keep scrolling content clear of the scrollbar.
- Use `panel-caption` for section names, `panel-title` for objects and `panel-detail` for supporting text. In Properties, align labels and values with `Grid.property-row`. Below 220 units, stack values below their labels and layer actions below the name. Keep full names available on demand.
- In Layers, keep the current row highlighted with a semibold accent name. Center the vertical [StateMark](#statemark) on the full row, including any wrapped actions. Use the stacked card dimensions of 3 units wide, inset 4 units from the left, with a length of 35% of the row height limited to 16–40 units. Align swatches and names across rows without reserving a checkmark column.
- Keep pending actions in a `panel-footer` outside the scroll area. Keep the Script editor, feedback and drawing target visible together. A long filename must leave the unsaved indicator visible.
- Check docked panels at 160 units wide, with Script open and after restoring wide panel sizes on a smaller screen. Resizing the window should preserve the user's preferred widths and the Viewer’s minimum width.

## Dialogs

Use [DialogStyles.axaml](../src/DatumForge.App/DialogStyles.axaml) for app-owned dialogs. Keep the system file and folder pickers native.

- Let the workspace host dim the editor with `DfModalScrim` and draw the frame, background and shadow. Clip edge-to-edge content inside the frame so the shadow remains visible and the corners stay rounded.
- Clicking the dimmed workspace cancels a dialog without activating the control underneath. For Unsaved changes and Delete layer, set `RequiresDecision="True"` and place a `TextBlock` with `Classes="caution decision-hint"` beside the title. An outside click highlights the frame and reveals the reminder. Cancel and Esc remain available.
- Use [ModalDialog](../src/DatumForge.App/Views/ModalDialog.cs) with `Classes="dialog prompt"` for a centered prompt inside the workspace. The host blocks the editor and drawing shortcuts until the prompt closes, then restores focus. Use a `Grid.dialog-layout` with `Auto,*,Auto` rows for a [DialogHeader](../src/DatumForge.App/Views/DialogHeader.cs), a `ScrollViewer.dialog-body` and a `Border.dialog-footer`. Prompts grow up to 640 units high. Keep both bars full width and visible while the body scrolls.
- Reuse the command icon in the header and put the `TextBlock.dialog-title` and any context inside it. The header close button cancels through the dialog's dismissal guard. Style Cancel with `action quiet` and reserve the solid accent for the primary action.
- Group fields in `StackPanel.dialog-sections`. Use `StackPanel.form-field` for a label, input and any correction. Use `Border.dialog-group` for a summary or preview. Keep the name of the affected object and the consequence of a destructive action readable.
- Focus the first useful input or available choice. Put Cancel before the primary verb in `StackPanel.actions`. Esc cancels and Enter activates a safe default. [Delete layer](../src/DatumForge.App/Views/DeleteLayerDialog.axaml) has no destructive default. [Unsaved changes](../src/DatumForge.App/Views/UnsavedChangesDialog.axaml) keeps Discard separate and Save as the default.
- For a modal with multiple sections, use `Classes="dialog"` and a `dialog-page` per section, as in [Settings](../src/DatumForge.App/Views/SettingsWindow.axaml). Keep the shared footer outside the scrolling pages.
- For tools with a drawing preview, follow the split inspector in [DraftForm](../src/DatumForge.App/Views/DraftForm.axaml). Keep parameters or a selection list on the left. Let the inspector scroll independently and align short parameter labels beside their inputs. Use the full remaining height for the right-hand `Border.preview-pane`. Put `Grid.preview-tools` above the canvas so buttons never intercept drawing gestures. Keep results and validation in `StackPanel.preview-readout` below the canvas. Reserve the footer for actions that apply or dismiss the tool.

## Menus and context menus

[MenuStyles.axaml](../src/DatumForge.App/MenuStyles.axaml) covers command menus, editor context menus and anchored flyouts. Use `MenuFlyout` for a button's list of commands. Keep the editor's built-in context menu so selection, clipboard access and read-only restrictions work as expected. Use a `Flyout` for settings or other content that stays open while the user interacts with it.

- Use the shared floating surface with a 12-unit inset. Keep command rows at least 30 high with 12 horizontal padding. Separate groups with a single `DfDivider` line. Use `TextBlock.menu-caption` for a short group name and `TextBlock.flyout-title` for a settings title.
- Name the action in sentence case. Use `InputGesture` for the available shortcut, aligned separately from the label. Keep disabled actions legible and skip them during keyboard navigation.
- Bind the vertical [StateMark](#statemark) to `IsChecked`. Hover and arrow keys highlight the row under consideration while the mark stays with the current choice. Esc dismisses the menu without changing the choice or cancelling pending input.
- Center the mark vertically, inset 4 units from the left. In **Line weights** and **Zoom**, use a 3 × 16 mark inside the existing padding. Align labels with the other commands and leave no checkmark column. When zoom falls between presets, leave every preset unmarked.
- For diagram rows such as **Arc point order**, reuse the [ribbon option templates](../src/DatumForge.App/Views/ArcOrderMenu.axaml). Use a 3-unit mark at 35% of the row height, limited to 16–40 units. Keep the label and explanation together and provide an accessible name for a visual header.
- For a permanent section menu such as Settings, use `ListBox.navigation`. A leading bar marks the open page while the user moves the pointer over other sections.

## Tooltips

Use a tooltip to identify an icon, reveal a clipped value or explain what an action does. Skip it when it would only repeat a visible label. Keep essential instructions, errors and consequences visible without hovering. Use a flyout for interactive content.

| Situation | Content | Example |
| --- | --- | --- |
| Simple action | One line with the action name and assigned shortcut, if any | **Save (Ctrl+S)** |
| Extended help | Action name on the first line, then one short sentence explaining the effect or next step | **Grid snap**<br>Snap to grid points even when the grid is hidden. |
| Split button | Give each target its own tip describing what a click will do | **Pause snapping aids** on the active toggle and **Configure snapping aids** on the arrow |
| Disabled action | Explain what would enable it. Make the explanation available to keyboard users even if the control cannot receive focus. | **Delete layer**<br>Unlock this layer before deleting it. |
| Truncated text | Show the full value, preserving punctuation and case. Wrap long paths. | **Casing assembly — section A** |

Use the current key binding and omit the parentheses when unassigned. Follow [`BuildShortcutToolTip`](../src/DatumForge.App/ViewModels/MainViewModel.cs) for the format. Update state-dependent wording when the action changes. Use the same command name and shortcut in the ribbon, panels and status bar.

Set `ToolTip.Tip` to a string for simple help or bind it to a [`CommandTip`](../src/DatumForge.App/ViewModels/MainViewModel.ToolTips.cs) for a title and explanation. [App.axaml](../src/DatumForge.App/App.axaml) defines both presentations. Keep keyboard and pointer behavior in [ToolTipInteraction](../src/DatumForge.App/Controls/ToolTipInteraction.cs).

### Appearance and behavior

- **Shared style** — Use one application-level `ToolTip` style for both themes. Use `DfHeader` with a 1-unit `DfBorder`, radius 7, horizontal padding 12 and vertical padding 8. Wrap at 320 units. Use 13 regular in `DfText` for simple tips. For extended tips use a 13 semibold title, a 4-unit gap and 12 regular in `DfSecondary` for the explanation.
- **Placement** — Anchor below ribbon controls, above the status bar and beside panel controls where space allows. Flip at window edges. Keep the target, nearby input and drawing crosshair clear.
- **Timing** — Use a shared 500 ms hover delay. Also expose tips on keyboard focus. Keep them visible while the trigger or tip is hovered or the trigger has focus. Dismiss on activation, Esc or leaving both. Never move focus to the tip.
- **Drawing input** — Esc dismisses a visible tip first and leaves the pending drawing command intact. Suppress tips during drags and while the control's menu or flyout is open.

## Interaction

- **Forms** — Follow the [dialog conventions](#dialogs) for focus, cancellation and safe defaults.
- **Edits** — Keep the entered value on error. Say what to change beside the field. For a live Properties edit, Enter applies a valid value and Esc cancels the preview. Keep the footer reachable while the body scrolls.
- **Focus** — Tab follows reading order. Esc closes the innermost open surface first. Dismissing a floating ribbon must consume the outside click so it cannot place a point. Preserve editor-specific shortcuts and pending drawing input.
- **Repeated commands** — Bind both entry points to the same state and command. Opening options must leave the mode unchanged. Reuse the same option content where practical, as the ribbon and status bar do for snapping.

## Lists and tables

Use [ListStyles.axaml](../src/DatumForge.App/ListStyles.axaml) for repeated rows. Use a `list-action` button for a single action such as opening a recent drawing. Use `list-row` for several related controls and mark the current item with a selected surface and a vertical [StateMark](#statemark). Keep its selection visible when hovering over another row.

Use a fixed header above scrolling `table-row` items. Give the header and rows the same column widths and gaps. Separate rows with a single divider and highlight the row under the pointer or containing keyboard focus. Let labels wrap and keep the action columns aligned.

## Scrollbars and splitters

Keep native scrollbar sizing, auto-hide, wheel and page behavior. [ScrollStyles.axaml](../src/DatumForge.App/ScrollStyles.axaml) gives horizontal and vertical thumbs the same rest, hover and drag colors. Keep text and actions clear of the track.

Use a 6-unit splitter between docked modules. Show keyboard focus and a separate drag state. Name the two adjacent modules and allow resizing with the Left and Right arrow keys.

## Notifications and feedback

Use [shared feedback styles](../src/DatumForge.App/FeedbackStyles.axaml) for short messages next to the affected control. Give the user a reason and a next step. Wrap the text and use polite live announcements for changing messages. Keep continuous pointer readouts out of live regions.

- Use `feedback` for information, `field-error` for an invalid value or failed action and `caution` for an inline constraint. Hide cleared errors.
- Pair a `warning` surface with the triangle icon and `warning-text` for consequences that deserve a banner or prompt. Keep dismissal accessible when the message scrolls. A dismissed project banner leaves the affected tab marked.
- In an `empty-state`, use an `empty-title` to explain what is missing and a short hint to help the user proceed.

## Viewport overlays

Use `DfOverlay` with a one-unit `DfStrongBorder` and a five-unit radius for both the idle coordinates and the [floating readout](../src/DatumForge.App/Controls/DrawingViewport.Feedback.cs). Set numbers in `DfCodeFont`. Give the active measurement the accent color and distinguish snap guidance with `DfWarning`. Keep the mode, coordinates and keyboard prompt readable when space is tight by moving coordinates below the mode and wrapping long hints.

Keep overlays out of hit testing. Leave room around the pointer, reference points and active preview. Switch overlay colors in place when the theme changes. Preserve document colors, snap symbols and geometry.

## Accessibility and responsive layout

Give every focusable control an accessible name. Include the current value or context in automation help when the name alone leaves out the active grid spacing, zoom, module or shortcut. Use the same bindings as the visible controls. Keep dynamic feedback polite and avoid announcing pointer motion.

- Use a visible `DfFocus` outline. Tab through visible actions in reading order. Make sure a keyboard user can leave a control, dismiss its tip and continue a pending command.
- For a single-line title or status that can run out of space, use [OverflowTextBlock](../src/DatumForge.App/Controls/OverflowTextBlock.cs). When clipped it enters the tab order and offers the full text on hover and focus. When the label fits, it needs neither a tab stop nor a duplicate tip.
- Test the workspace and Settings at minimum size, including fractional scaling. Check the last item in each scrolling strip, the command line, status and footer actions. Preserve the drawing area when narrowing the window. Let long descriptions wrap and keep the full text of trimmed values accessible.

## Implementation notes

1. Start with [App.axaml](../src/DatumForge.App/App.axaml). It loads shared button, input, tab, ribbon, menu, panel and dialog styles and defines icons and tooltips. Use a view for layout, bindings and genuinely local behavior.
2. When a role recurs, move its common sizing, typography and states into one shared style. Keep density separate from meaning. For a repeated composite control, share a template or control as in [ArcOrderMenu.axaml](../src/DatumForge.App/Views/ArcOrderMenu.axaml).
3. Add a new color role only when the existing roles cannot express it. Define it for both themes. Avoid local hex colors for app controls. Keep document colors and geometry out of the app palette.
4. If a new pattern is necessary, describe when to use it here and link its shared implementation in the same change. For a one-off exception, explain the constraint beside the control.

## Review a UI change

- Compare the changed control with another instance of its role. Check both themes, including a live preview and Cancel.
- Check that action icons use shared vector geometry. Verify tooltip placement at window edges, keyboard access, disabled explanations and remapped shortcuts.
- Check the minimum window size (currently 1024 × 680 for the workspace and 760 × 540 for Settings), a narrow module, long names and increased display scaling. Verify that focus, labels, errors and actions stay visible or reachable by scrolling.
- Exercise keyboard and pointer input, including selected hover, disabled states, invalid input and dismissal during a drawing command.
- For [StateMark](#statemark), toggle a mode on and off and check that the label stays in place. In a group of dialog tabs, verify that only the selected tab is marked and all labels stay centered. See the [Sheet output tests](../tests/DatumForge.Tests/DrawingAidsBarTests.SheetOutput.cs).
- Switch between [selection cards](#selection-cards) and resize the group. Verify that only the selected card shows a mark and that its length follows the card within the limits for its orientation. See the [selection card tests](../tests/DatumForge.Tests/DrawingAidsBarTests.SelectionCards.cs).
- For behavior changes, add headless coverage. [SettingsWindowTests](../tests/DatumForge.Tests/SettingsWindowTests.cs) covers live themes and [DrawingAidsBarTests](../tests/DatumForge.Tests/DrawingAidsBarTests.cs) covers shared state, ribbon alignment and dismissal. Record visual checks separately.
