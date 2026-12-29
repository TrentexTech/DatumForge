using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class MechanicalDialog : Window
{
    private sealed record Field(string Name, string Value, params string[] Choices);
    private sealed record Tool(string Name, string Code, string Hint, params Field[] Fields);

    private static readonly Field Direction = new("Direction", "Down", "Up", "Down", "Left", "Right");
    private static readonly Field Side = new("Side", "Right", "Left", "Right");
    private static readonly Tool[] Tools =
    [
        new("Projected edges", "PROJECT", "Select original geometry. Linked edges follow the source across views.",
            Direction, new("Gap", "20"), new("Depth", "50")),
        new("Enlarged detail", "DETAIL", "Select the features to copy. Offsets move the center of the detail. Dimensions show the original size.",
            new("Detail letter", "B"), new("Enlargement", "3"), new("X offset", "150"), new("Y offset", "0")),
        new("Axial section", "AXIAL", "Select the end outline and bore circle. Include a concentric seat circle for a stepped bore. Measure depths and positions from the left end.",
            new("Body length", "88"), new("Seat depth (0 for none)", "20"),
            new("Oil hole Ø (0 for none)", "6"), new("Oil hole position", "50"),
            new("Gap to right", "25"), new("Hatch spacing", "3"), new("Section letter", "A")),
        new("Name view", "VIEW", "Select the objects that belong together. Select by view recalls the group.", new Field("View name", "Front")),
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
        new("Link dimensions", "LINK", "Select dimensions together with the geometry they measure. References must match unambiguously."),
        new("Detach references", "UNLINK", "Select linked dimensions or projected edges to freeze their current geometry."),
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

    public MechanicalDialog(DrawingCommandEngine engine)
    {
        InitializeComponent();
        _engine = engine;
        PreviewCanvas.Layout = new() { ShowGrid = false };
        PreviewCanvas.SizeChanged += (_, _) => PreviewCanvas.Navigate("ZoomAll");
        Operation.SelectionChanged += (_, _) => ShowInputs();
        ToolSearch.TextChanged += (_, _) => FilterTools();
        FilterTools();
    }

    private Tool? SelectedTool => Tools.FirstOrDefault(tool => tool.Name == Operation.SelectedItem as string);

    private void FilterTools()
    {
        var query = ToolSearch.Text?.Trim() ?? "";
        var previous = SelectedTool;
        var matches = Tools.Where(t => t.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            t.Code.Contains(query, StringComparison.OrdinalIgnoreCase)).Select(t => t.Name).ToArray();
        Operation.ItemsSource = matches;
        Operation.SelectedItem = previous != null && matches.Contains(previous.Name) ? previous.Name : matches.FirstOrDefault();
        if (matches.Length == 0) ShowInputs();
    }

    private void ShowInputs()
    {
        Fields.Children.Clear();
        _read.Clear();
        Parameters.ScrollToHome();
        if (SelectedTool is not { } tool)
        {
            ToolName.Text = "No matching tool";
            Hint.Text = "Try another name or command.";
            ApplyDraft.IsEnabled = false;
            PreviewCanvas.Drawing = null;
            Feedback.Text = CommandPreview.Text = _command = null;
            return;
        }
        ToolName.Text = tool.Name;
        Hint.Text = tool.Hint;
        foreach (var field in tool.Fields)
        {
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
                box.TextChanged += (_, _) => Refresh();
                _read.Add(() => box.Text?.Trim() ?? "");
                input = box;
            }
            AutomationProperties.SetName(input, field.Name);
            Fields.Children.Add(new StackPanel
            {
                Classes = { "form-field" },
                Children = { new TextBlock { Text = field.Name, Classes = { "field-label" } }, input }
            });
        }
        Refresh();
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
            ActiveLayerId = drawing.ActiveLayerId,
            Layers = drawing.Layers.Select(l => l.Clone()).ToList(),
            Entities = drawing.Entities.Where(e => tool.Code is "SHEET" or "SPACE" or "ALIGN" or "CAPTION" or "UNGROUP" or "DETAIL" or "AXIAL" or "ROW" ||
                _engine.Selection.Contains(e.Id))
                .Select(e => e.Clone()).ToList()
        };
        var session = new DrawingCommandEngine(preview)
        {
            MeasureTextInEms = _engine.MeasureTextInEms,
            LineHeightInEms = _engine.LineHeightInEms
        };
        session.SetSelection(_engine.Selection);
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
        PreviewCanvas.Navigate("ZoomAll");
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
    private void Apply_OnClick(object? sender, RoutedEventArgs e)
    {
        Refresh();
        if (_command is not null) Close(_command);
    }
}
