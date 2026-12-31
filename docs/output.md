# Sheet output

Open **File → Sheet output** with a drawing active. The preview starts with a fitted A4 sheet for each drawing if you have no saved sheets. In a project, you can combine views from different drawings. An independently opened drawing has its own sheets.

## Prepare a page

1. Use the sheet list above the preview to change pages. **Add sheet** starts a page for the active drawing. **Remove** takes the selected page out of this layout.
2. On **Paper**, enter a sheet name, choose A0–A5, Letter, Legal, Tabloid or Custom, and set orientation and four margins. Measurements use millimetres. A custom page can be 25–5000 mm on each side.
3. Enable **Add frame and title block** to reuse the [Sheet Designer](mechanical.md#sheet-templates) template with the sheet name, drawing number, revision and material. Leave it off if the drawing already contains its own frame.
4. Choose **Apply layouts**, then save the drawing or project to keep the layouts. **Close** or Esc drops unapplied layout edits. You can print and export without applying. Neither operation edits model geometry.

## Arrange viewports

Under **Viewports**, split the selected rectangle to create another viewport, then select its source drawing and optionally a visible named view. Use **Fit** in the scale field for automatic sizing, or enter a scale such as `1:2` or `2:1`. Rotation is counterclockwise in degrees. Turn off automatic centering to enter a center point in drawing units.

Left and top edges are measured from the paper's upper left. Set the width and height to crop a view. Turn off individual layers to hide them in this viewport. The source drawing's hidden and non-printing layers remain excluded. **Lock viewport** fixes its position and settings. Unlocked rectangles resize proportionally when the paper or margins change. Unlock a rectangle before choosing a paper size that would cut it off.

**Guides** shows the printable margins and viewport edges. These guides and the preview zoom controls have no effect on output. The printable area here uses your chosen margins. Keep them within your printer's capabilities.

## Export or print

On **Output**, choose the current sheet, all sheets, or a checked selection. Pages follow the sheet list order. Monochrome uses black ink. Grayscale converts layer colors to gray. Color keeps the original colors, which can be very light on white paper.

At 100%, a 1:2 viewport prints a 100 mm part at 50 mm while keeping the layer pen widths. Changing the print percentage scales the whole layout about the page center, including the frame and pens, and may clip edges. Use 100% and an explicit viewport scale for dimensionally accurate prints. Automatic or mixed scales show NTS in the title block.

- **Export PDF** creates one vector document with selectable text and embedded fonts. Edit the title, author and subject on **Output**. Enable PDF layers to toggle source layers and the sheet frame in a compatible reader. When printing the resulting PDF, choose actual size.
- **Print** uses the selected installed printer and copy count. Check the destination and choose **Confirm print** to submit. Windows uses the printer driver. Linux and macOS need CUPS with `lpstat` and `lp`. Changes of paper size can produce separate CUPS jobs. Printer margins and supported media depend on the driver.
- **Save preset** stores the printer, copy count, color mode, print percentage and PDF layer setting locally. Reuse a name to replace a preset. Paper and viewport geometry stay with the document.
