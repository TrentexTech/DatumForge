using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class MechanicalDialog : ModalDialog
{
    private sealed record Field(string Name, string Value, params string[] Choices);
    private sealed record Tool(string Name, string Code, string Hint, params Field[] Fields);

    private static readonly Field Direction = new("Direction", "Down", "Up", "Down", "Left", "Right");
    private static readonly Field Side = new("Side", "Right", "Left", "Right");
    private static readonly Tool[] Tools =
    [
        new("Projected edges", "PROJECT", "Select original geometry. Linked edges follow the source across views.",
            Direction, new("Gap", "20"), new("Depth", "50")),
        new("Spur gear", "GEAR", "External involute profile with simplified roots. Click the preview to place the center or enter coordinates. Lengths use drawing units.",
            new("Teeth", "24"), new("Module", "2"), new("Pressure angle (°)", "20"),
            new("Bore Ø (0 for none)", "0"), new("Center X", "0"), new("Center Y", "0"), new("Rotation (°)", "0")),
        new("Enlarged detail", "DETAIL", "Enter the final scale, for example 3:1. A plain number multiplies the source scale. Offsets move the detail center.",
            new("Detail letter", "B"), new("Detail scale", "3:1"), new("X offset", "150"), new("Y offset", "0")),
        new("Detail marker", "DETAILMARK", "Select the source area. Add a boundary and a linked caption to an existing view.",
            new("Destination view", ""), new("Detail letter", "B")),
        new("Section marker", "CUTMARK", "Select the source outline. Place a cutting plane and link its arrows to an existing view.",
            new("Destination view", ""), new("Section letter", "A"), new("Cut direction", "Horizontal", "Horizontal", "Vertical"), new("Cut coordinate or Mid", "Mid")),
        new("Relabel marker", "RELABEL", "Select a marker or its caption to change the letter on both views.", new Field("New letter", "C")),
        new("Refresh projection", "SYNC", "Select a projected edge or a source view member. Refresh the linked edges after unlocking their layer."),
        new("Axial section", "AXIAL", "Select the end outline and bore circle. Include a concentric seat circle for a stepped bore. Measure depths and positions from the left end.",
            new("Body length", "88"), new("Seat depth (0 for none)", "20"),
            new("Oil hole Ø (0 for none)", "6"), new("Oil hole position", "50"),
            new("Gap to right", "25"), new("Hatch spacing", "3"), new("Section letter", "A")),
        new("Create view", "VIEW", "Select objects on the sheet. Enter the drawn scale, such as 3:4, or NTS for an illustration.",
            new("View name", "Front"), new("Drawn scale", "1")),
        new("Add to view", "ADDVIEW", "Include the selection in an existing view. Measurements adopt its scale.", new Field("Destination view", "")),
        new("Remove from view", "REMOVEVIEW", "Release only the selected members. Their sizes and positions stay the same."),
        new("Rename view", "RENAMEVIEW", "Choose a unique name. Custom text stays unchanged.", new Field("New name", "")),
        new("Position view", "PLACEVIEW", "Place the view origin at these sheet coordinates.", new("Origin X", "0"), new("Origin Y", "0")),
        new("Rescale view", "SCALEVIEW", "Enter the new scale. Use 2 for 2:1 or 0.5 for 1:2. Measurements keep their true values.", new Field("New scale", "1")),
        new("Calibrate view", "CALIBRATEVIEW", "Set the drawn scale without resizing. Enter NTS to mark an illustration, or a ratio to restore measurements.", new Field("Drawn scale", "1")),
        new("Rotate view", "ROTATEVIEW", "Set the angle counterclockwise about the view origin.", new Field("Angle (°)", "0")),
        new("Hide view", "HIDEVIEW", "Hide this view without changing its layers. Hidden views are excluded from SVG export.", new Field("Visible view", "")),
        new("Show view", "SHOWVIEW", "Restore a hidden view. Hidden layers stay hidden.", new Field("Hidden view", "")),
        new("Align view", "ALIGN", "Pick any member of the moving view. Match the center X or Y of another named view.",
            new("Coordinate", "X", "X", "Y"), new("Reference view", "Front")),
        new("Caption view", "CAPTION", "Pick any member of a view. Auto uses the view name.", new("Caption or Auto", "Auto"), new("Height", "3.5")),
        new("Ungroup view", "UNGROUP", "Remove grouping from the entire view. This keeps the geometry and measurements."),
        new("Extend title block", "ROW", "Select the top horizontal edge, a rectangle or the title block. Repeat to add another row.",
            new("Field name", "SCALES"), new("Value", "Detail B 3:1"), new("Height or Auto", "Auto")),
        new("Construction guides", "GUIDES", "Select original geometry. The dotted Construction layer does not print.",
            Direction, new("Gap", "0"), new("Length", "100")),
        new("Hatch", "HATCH", "Select closed boundaries together. Nested loops leave openings.",
            new("Spacing", "3"), new("Angle (°)", "45")),
        new("Plate section", "SECTION", "Select a plate outline and through holes. A horizontal cut produces a hatched section below the part.",
            new("Cut Y or Mid", "Mid"), new("Plate thickness", "20"), new("Gap", "25"), new("Spacing", "3"), new("Section letter", "A")),
        new("Counterbore", "COUNTERBORE", "Select one or more equal through circles.",
            new("Recess diameter", "14"), new("Depth", "6"), Side),
        new("Countersink", "COUNTERSINK", "Select one or more equal through circles.",
            new("Mouth diameter", "16"), new("Included angle (°)", "90"), Side),
        new("Tapped hole", "TAP", "Select equal pilot circles for metric through threads. Enter nominal size and pitch in mm.",
            new("Nominal diameter (mm)", "10"), new("Pitch (mm)", "1.5"), Side),
        new("Datum tag", "DATUM", "Select a line. Left and right are relative to its drawing direction.",
            new("Letter", "A"), Side),
        new("Machined surface", "FINISH", "Select a line. The symbol attaches at its midpoint.",
            new("Ra (µm)", "3.2"), Side),
        new("Link dimensions and leaders", "LINK", "Select annotations to find visible sources in their view. Include specific geometry to resolve ambiguity."),
        new("Detach references", "UNLINK", "Select linked dimensions, leaders or projected edges to freeze their current geometry."),
        new("Reference dimension", "REFERENCE", "Mark dimensions as informational with REF. Their live measurements and tolerances are preserved.",
            new Field("Reference", "On", "On", "Off")),
        new("Tolerance or fit", "TOLERANCE", "Replace the selected dimension labels with a live measurement and suffix. Use Clear to reset.",
            new Field("Tolerance or fit", "±0.02")),
        new("Space annotations", "SPACE", "Select horizontal or vertical dimensions and leaders. Positive places dimensions above or right, negative below or left.",
            new("Side", "Positive", "Positive", "Negative"), new("Spacing", "10")),
        new("Isometric or oblique view", "ISO", "Select face geometry. Offsets move the view center. For depth, select a rectangle with details or a single round face.",
            new("Plane", "Top", "Top", "Left", "Right", "Cabinet"), new("X offset", "150"), new("Y offset", "0"), new("Depth", "0")),
        new("Sheet and title block", "SHEET", "Frame visible printable geometry. Auto fits the sheet around it without resizing the part.",
            new("Landscape sheet", "A3", "A4", "A3", "Letter"), new("Scale denominator or Auto", "Auto"),
            new("Drawing number", "001"), new("Title", "PART"), new("Material", "—"), new("Revision", "A")),
    ];

    internal static IEnumerable<string> Codes => Tools.Select(t => t.Code);

    internal static string? Usage(string code)
    {
        var tool = Tools.FirstOrDefault(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
        return tool == null ? null : $"DRAFT {tool.Code}  " + string.Join("  ·  ", tool.Fields.Select(f => f.Name));
    }

    private readonly DrawingCommandEngine _engine;
    private readonly List<Func<string>> _read = [];
    private string? _command;

    public MechanicalDialog() : this(new DrawingCommandEngine()) { }

    private readonly bool _viewsOnly;
    private bool _changingView;
    private static bool IsViewTool(string code) => code.EndsWith("VIEW", StringComparison.Ordinal) ||
        code is "ALIGN" or "CAPTION" or "UNGROUP";
    private DrawingView? SourceView => ViewSource.IsVisible
        ? _engine.Drawing?.Views.FirstOrDefault(v => v.Name == ViewPicker.SelectedItem as string) : null;
    internal Guid? SourceViewId => SourceView?.Id;

    private Guid? _preferred;
    private Guid[] _focus = [];
    private bool _fitSelection;
    private bool _manual;
    private TextBox? _centerX, _centerY;

    public MechanicalDialog(DrawingCommandEngine engine, bool viewsOnly = false, Guid? preferred = null, bool create = false,
        string? operation = null)
    {
        InitializeComponent();
        _engine = engine;
        _viewsOnly = viewsOnly;
        _preferred = preferred;
        if (viewsOnly) Heading.Text = "Drawing views";
        ViewPicker.SelectionChanged += (_, _) =>
        {
            if (!_changingView) ShowInputs(keepView: true);
        };
        PreviewCanvas.Layout = new() { ShowGrid = false };
        PreviewCanvas.SizeChanged += (_, _) => Fit();
        PreviewCanvas.AddHandler(PointerWheelChangedEvent, (_, _) => _manual = true, RoutingStrategies.Tunnel);
        PreviewCanvas.AddHandler(PointerPressedEvent, (_, e) =>
        {
            _manual = true;
            var pointer = e.GetCurrentPoint(PreviewCanvas);
            if (!pointer.Properties.IsLeftButtonPressed || _centerX == null || _centerY == null) return;
            var point = PreviewCanvas.ToWorld(pointer.Position);
            _centerX.Text = point.X.ToString("G12");
            _centerY.Text = point.Y.ToString("G12");
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Operation.SelectionChanged += (_, _) => ShowInputs();
        ToolSearch.TextChanged += (_, _) => FilterTools();
        FilterTools();
        if (operation != null && Tools.FirstOrDefault(t => t.Code == operation) is { } initial)
            Operation.SelectedItem = initial.Name;
        if (!create && viewsOnly && (preferred != null || engine.Drawing is { } drawing && drawing.Views.Any(v => v.MemberIds.Any(engine.Selection.Contains))))
            Operation.SelectedItem = "Position view";
    }

    private Tool? SelectedTool => Tools.FirstOrDefault(tool => tool.Name == Operation.SelectedItem as string);

    private void FilterTools()
    {
        var query = ToolSearch.Text?.Trim() ?? "";
        var previous = SelectedTool;
        var matches = Tools.Where(t => !_viewsOnly || IsViewTool(t.Code))
            .Where(t => t.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            t.Code.Contains(query, StringComparison.OrdinalIgnoreCase)).Select(t => t.Name).ToArray();
        Operation.ItemsSource = matches;
        Operation.SelectedItem = previous != null && matches.Contains(previous.Name) ? previous.Name : matches.FirstOrDefault();
        if (matches.Length == 0) ShowInputs();
    }

    private void ShowInputs(bool keepView = false)
    {
        Fields.Children.Clear();
        _centerX = _centerY = null;
        _read.Clear();
        Parameters.ScrollToHome();
        if (SelectedTool is not { } tool)
        {
            ViewSource.IsVisible = false;
            ToolName.Text = "No matching tool";
            Hint.Text = "Try another name or command.";
            ApplyDraft.IsEnabled = false;
            PreviewCanvas.Drawing = null;
            Feedback.Text = CommandPreview.Text = _command = null;
            return;
        }
        ToolName.Text = tool.Name;
        Hint.Text = tool.Hint;
        var views = _engine.Drawing?.Views ?? [];
        var visible = views.Where(v => v.IsVisible).OrderBy(v => v.Name).ToArray();
        ViewSource.IsVisible = tool.Code is "ALIGN" or "CAPTION" or "UNGROUP" or "RENAMEVIEW"
            or "PLACEVIEW" or "ROTATEVIEW" or "SCALEVIEW" or "CALIBRATEVIEW";
        if (ViewSource.IsVisible && !keepView)
        {
            _changingView = true;
            var selected = visible.FirstOrDefault(v => v.Id == _preferred) ??
                visible.FirstOrDefault(v => v.MemberIds.Any(_engine.Selection.Contains));
            ViewPicker.ItemsSource = visible.Select(v => v.Name).ToArray();
            ViewPicker.SelectedItem = selected?.Name ?? visible.FirstOrDefault()?.Name;
            _changingView = false;
        }
        var source = SourceView;
        if (source != null) _preferred = source.Id;
        _manual = false;
        _fitSelection = source != null && tool.Code is not ("ALIGN" or "PLACEVIEW") || tool.Code is "DETAIL" or "GEAR";
        ViewSummary.Text = source == null ? "Choose a visible view." :
            $"{source.MemberIds.Length} objects · {source.DisplayScale} · {source.RotationDegrees:G6}°";
        foreach (var parameter in tool.Fields)
        {
            var field = parameter;
            if (field.Name is "Destination view" or "Reference view" or "Visible view" or "Hidden view")
            {
                var choices = views.Where(v => v.IsVisible == (tool.Code != "SHOWVIEW") && v.Id != source?.Id)
                    .Select(v => v.Name).Order().ToArray();
                var combo = new ComboBox
                {
                    ItemsSource = choices,
                    SelectedIndex = choices.Length == 0 ? -1 : 0,
                    PlaceholderText = "No matching view",
                    Classes = { "form" }
                };
                combo.SelectionChanged += (_, _) => Refresh();
                _read.Add(() => combo.SelectedItem?.ToString() ?? "");
                AddField(field.Name, combo);
                continue;
            }
            if (source != null)
                field = field with
                {
                    Value = field.Name switch
                    {
                        "Origin X" => source.Origin!.Value.X.ToString("R"),
                        "Origin Y" => source.Origin!.Value.Y.ToString("R"),
                        "Drawn scale" => source.DisplayScale,
                        "New scale" => DrawingView.FormatScale(source.Scale),
                        "Angle (°)" => source.RotationDegrees.ToString("R"),
                        "New name" => source.Name,
                        _ => field.Value
                    }
                };
            Control input;
            if (field.Choices.Length > 0)
            {
                var combo = new ComboBox { ItemsSource = field.Choices, SelectedItem = field.Value, Classes = { "form" } };
                combo.SelectionChanged += (_, _) => Refresh();
                _read.Add(() => combo.SelectedItem?.ToString() ?? "");
                input = combo;
            }
            else
            {
                var box = new TextBox { Text = field.Value, Classes = { "form" } };
                if (field.Name == "Center X") _centerX = box;
                if (field.Name == "Center Y") _centerY = box;
                box.TextChanged += (_, _) => Refresh();
                _read.Add(() => box.Text?.Trim() ?? "");
                input = box;
            }
            AddField(field.Name, input);
        }
        Refresh();

        void AddField(string label, Control input)
        {
            AutomationProperties.SetName(input, label);
            Fields.Children.Add(new StackPanel
            {
                Classes = { "form-field" },
                Children = { new TextBlock { Text = label, Classes = { "field-label" } }, input }
            });
        }
    }

    private void Refresh()
    {
        if (_engine.Drawing is not { } drawing || SelectedTool is not { } tool) return;
        var args = _read.Select(read => "\"" + read().Replace("\"", "\"\"") + "\"");
        var command = $"DRAFT {tool.Code} {string.Join(' ', args)}";
        var preview = new DrawingDocument
        {
            Units = drawing.Units,
            DimensionStyle = drawing.DimensionStyle,
            LetteringFont = drawing.LetteringFont,
            ActiveLayerId = drawing.ActiveLayerId,
            Layers = drawing.Layers.Select(l => l.Clone()).ToList(),
            Entities = drawing.Entities.Where(e => IsViewTool(tool.Code) || tool.Code is "GEAR" or "SHEET" or "SPACE" or "DETAIL" or "AXIAL" or "ROW" or "LINK"
                or "CUTMARK" or "DETAILMARK" or "RELABEL" or "SYNC" ||
                _engine.Selection.Contains(e.Id))
                .Select(e => e.Clone()).ToList()
        };
        var session = new DrawingCommandEngine(preview)
        {
            MeasureTextInEms = _engine.MeasureTextInEms,
            LineHeightInEms = _engine.LineHeightInEms
        };
        if (SourceViewId is { } id) session.SelectView(id);
        else session.SetSelection(_engine.Selection);
        var result = session.Execute(command);
        ApplyDraft.IsEnabled = result.Success;
        _command = result.Success ? command : null;
        CommandPreview.Text = command;
        Feedback.Text = result.Message;
        var accent = new DrawingLayer { Color = "#38BDD0" };
        preview.Layers.Add(accent);
        if (result.Success)
            foreach (var entity in preview.Entities.Where(e => session.Selection.Contains(e.Id)))
                entity.LayerId = accent.Id;
        PreviewCanvas.Drawing = preview;
        _focus = session.Selection.ToArray();
        FocusPreview.IsEnabled = _focus.Length > 0;
        if (!_manual) Fit();
    }

    private void Fit()
    {
        if (_fitSelection) PreviewCanvas.FitPreview(_focus);
        else PreviewCanvas.Navigate("ZoomAll");
    }

    private void Focus_OnClick(object? sender, RoutedEventArgs e)
    {
        _manual = false;
        _fitSelection = true;
        Fit();
    }

    private void Fit_OnClick(object? sender, RoutedEventArgs e)
    {
        _manual = _fitSelection = false;
        Fit();
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
    private void Apply_OnClick(object? sender, RoutedEventArgs e)
    {
        Refresh();
        if (_command is not null) Close(_command);
    }
}
