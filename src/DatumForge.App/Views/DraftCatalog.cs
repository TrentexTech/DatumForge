namespace DatumForge.App.Views;

internal sealed record DraftField(string Name, string Value, params string[] Choices)
{
    internal string? Section { get; init; }
    internal bool BesidePrevious { get; init; }
}

internal sealed record DraftTool(string Name, string Code, string Hint, params DraftField[] Fields);

internal static class DraftCatalog
{
    private static readonly DraftField Direction = new("Direction", "Down", "Up", "Down", "Left", "Right");
    private static readonly DraftField Side = new("Side", "Right", "Left", "Right");
    private static readonly DraftField NoMark = new("[NOMARK]", "");
    private static readonly DraftField HoleNote = new("Size note (Left, Right or None)", "Right", "Left", "Right", "None");

    internal static readonly DraftTool[] Views =
    [
        new("Create view", "VIEW", "Select objects on the sheet. Enter the drawn scale, such as 3:4, or NTS for an illustration.",
            new("View name", "Front"), new("Drawn scale", "1")),
        new("Add to view", "ADDVIEW", "Include the selection in an existing view. Measurements adopt its scale.", new DraftField("Destination view", "")),
        new("Remove from view", "REMOVEVIEW", "Release only the selected members. Their sizes and positions stay the same."),
        new("Rename view", "RENAMEVIEW", "Choose a unique name. Custom text stays unchanged.", new DraftField("New name", "")),
        new("Position view", "PLACEVIEW", "Place the view origin at these sheet coordinates.", new("Origin X", "0"), new("Origin Y", "0")),
        new("Rescale view", "SCALEVIEW", "Enter the new scale. Use 2 for 2:1 or 0.5 for 1:2. Measurements keep their true values.", new DraftField("New scale", "1")),
        new("Calibrate view", "CALIBRATEVIEW", "Set the drawn scale without resizing. Enter NTS to mark an illustration, or a ratio to restore measurements.", new DraftField("Drawn scale", "1")),
        new("Rotate view", "ROTATEVIEW", "Set the angle counterclockwise about the view origin.", new DraftField("Angle (°)", "0")),
        new("Hide view", "HIDEVIEW", "Hide this view without changing its layers. Hidden views are excluded from SVG export.", new DraftField("Visible view", "")),
        new("Show view", "SHOWVIEW", "Restore a hidden view. Hidden layers stay hidden.", new DraftField("Hidden view", "")),
        new("Align view", "ALIGN", "Pick any member of the moving view. Match the center X or Y of another named view.",
            new("Coordinate", "X", "X", "Y"), new("Reference view", "Front")),
        new("Caption view", "CAPTION", "Pick any member of a view. Auto uses the view name.", new("Caption or Auto", "Auto"), new("Height", "3.5")),
        new("Ungroup view", "UNGROUP", "Remove grouping from the entire view. This keeps the geometry and measurements."),
    ];

    internal static readonly DraftTool[] Projection =
    [
        new("Projected edges", "PROJECT", "Select original geometry. Linked edges follow the source across views.",
            Direction, new("Gap", "20"), new("Depth", "50")),
        new("Isometric or oblique view", "ISO", "Select face geometry. Offsets move the view center. For depth, select a rectangle with details or a single round face.",
            new("Plane", "Top", "Top", "Left", "Right", "Cabinet"), new("X offset", "150"), new("Y offset", "0"), new("Depth", "0")),
        new("Construction guides", "GUIDES", "Select original geometry. The dotted Construction layer does not print.",
            Direction, new("Gap", "0"), new("Length", "100")),
        new("Refresh projection", "SYNC", "Select a projected edge or a source view member. Refresh the linked edges after unlocking their layer."),
    ];

    internal static readonly DraftTool[] Sections =
    [
        new("Plate section", "SECTION", "Select a plate outline and through holes. A horizontal cut produces a hatched section below the part.",
            new("Cut Y or Mid", "Mid"), new("Plate thickness", "20"), new("Gap", "25"), new("Spacing", "3"), new("Section letter", "A")),
        new("Axial section", "AXIAL", "Select the end outline and bore circle. Include a concentric seat circle for a stepped bore. Measure depths and positions from the left end.",
            new("Body length", "88"), new("Seat depth (0 for none)", "20"),
            new("Oil hole Ø (0 for none)", "6"), new("Oil hole position", "50"),
            new("Gap to right", "25"), new("Hatch spacing", "3"), new("Section letter", "A")),
        new("Section marker", "CUTMARK", "Select the source outline. Place a cutting plane and link its arrows to an existing view.",
            new("Destination view", ""), new("Section letter", "A"), new("Cut direction", "Horizontal", "Horizontal", "Vertical"), new("Cut coordinate or Mid", "Mid")),
    ];

    internal static readonly DraftTool[] Details =
    [
        new("Enlarged detail", "DETAIL", "Enter the final scale, for example 3:1. A plain number multiplies the source scale. Offsets move the detail center.",
            new("Detail letter", "B"), new("Detail scale", "3:1"), new("X offset", "150"), new("Y offset", "0")),
        new("Detail marker", "DETAILMARK", "Select the source area. Add a boundary and a linked caption to an existing view.",
            new("Destination view", ""), new("Detail letter", "B")),
        new("Relabel marker", "RELABEL", "Select a marker or its caption to change the letter on both views.", new DraftField("New letter", "C")),
    ];

    internal static readonly DraftTool[] Holes =
    [
        new("Through hole", "THROUGH", "Choose a screw size and fit for an ISO 273 clearance hole, or use Custom to enter the opening diameter.", HoleNote, NoMark),
        new("Counterbore", "COUNTERBORE", "The smaller opening goes all the way through. The wider recess has a flat bottom. Measure depth from the top surface.",
            new("Recess diameter", "14"), new("Recess depth", "6"), HoleNote, NoMark),
        new("Countersink", "COUNTERSINK", "The smaller opening widens into a cone at the top. The mouth is its widest part. Enter the full angle between the sloping sides.",
            new("Mouth diameter", "16"), new("Included angle (°)", "90"), HoleNote, NoMark),
        new("Tapped hole", "TAP", "Choose a metric size, then a coarse or fine pitch. The drill size updates for a cutting tap. Choose Custom to type your own pitch.",
            new("Thread diameter (mm)", "10"), new("Pitch (mm)", "1.5"), HoleNote, NoMark),
    ];

    internal static readonly DraftTool[] Symbols =
    [
        new("Datum tag", "DATUM", "Select a line. Left and right are relative to its drawing direction.",
            new("Letter", "A"), Side),
        new("Machined surface", "FINISH", "Select a line. The symbol attaches at its midpoint.",
            new("Ra (µm)", "3.2"), Side),
    ];

    internal static readonly DraftTool[] Gear =
    [
        new("Spur gear", "GEAR", "External involute profile with simplified roots. Lengths use drawing units. Click the preview to set the center.",
            new("Teeth", "24") { Section = "GEOMETRY" }, new("Module", "2") { BesidePrevious = true },
            new("Pressure angle (°)", "20"), new("Bore Ø (0 for none)", "0"),
            new("Center X", "0") { Section = "PLACEMENT" }, new("Center Y", "0") { BesidePrevious = true },
            new("Rotation (°)", "0")),
    ];

    internal static readonly DraftTool[] Sheet =
    [
        new("Sheet and title block", "SHEET", "Frame visible printable geometry. Auto fits the sheet without resizing the part.",
            new("Landscape sheet", "A3", "A4", "A3", "Letter") { Section = "PAPER" },
            new("Scale denominator", "Auto") { BesidePrevious = true },
            new("Drawing number", "001") { Section = "TITLE BLOCK" }, new("Title", "PART"),
            new("Material", "—"), new("Revision", "A") { BesidePrevious = true }),
        new("Extend title block", "ROW", "Select the top horizontal edge, a rectangle or the title block. Repeat to add another row.",
            new("Field name", "SCALES"), new("Value", "Detail B 3:1"), new("Height or Auto", "Auto")),
    ];

    internal static readonly DraftTool[] Annotations =
    [
        new("Tolerance or fit", "TOLERANCE", "Replace the selected dimension labels with a live measurement and suffix. Use Clear to reset.",
            new DraftField("Tolerance or fit", "±0.02")),
        new("Reference dimension", "REFERENCE", "Mark dimensions as informational with REF. Their live measurements and tolerances are preserved.",
            new DraftField("Reference", "On", "On", "Off")),
        new("Space annotations", "SPACE", "Select horizontal or vertical dimensions and leaders. Positive places dimensions above or right, negative below or left.",
            new("Side", "Positive", "Positive", "Negative"), new("Spacing", "10")),
        new("Link dimensions and leaders", "LINK", "Select annotations to find visible sources in their view. Include specific geometry to resolve ambiguity."),
        new("Detach references", "UNLINK", "Select linked dimensions, leaders or projected edges to freeze their current geometry."),
    ];

    // Hatch has its own interactive picker. Keep its DRAFT syntax available to command completion.
    private static readonly DraftTool[] Hatch =
    [
        new("Hatch", "HATCH", "Select closed boundaries together. Nested loops leave openings.",
            new("Spacing", "3"), new("Angle (°)", "45")),
    ];

    private static readonly DraftTool[] All =
        [.. Views, .. Projection, .. Sections, .. Details, .. Holes, .. Symbols, .. Gear, .. Sheet, .. Annotations, .. Hatch,
            new("New hole", "HOLE", "", new("Opening diameter", "8"), new("Center X", "0"), new("Center Y", "0"),
                HoleNote, new("[COUNTERBORE diameter depth | COUNTERSINK diameter angle | TAP diameter pitch]", ""), NoMark)];
    internal static IEnumerable<string> Codes => All.Select(t => t.Code);

    internal static string? Usage(string code)
    {
        var tool = All.FirstOrDefault(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
        return tool == null ? null : $"DRAFT {tool.Code}  " + string.Join("  ·  ", tool.Fields.Select(f => f.Name));
    }
}
