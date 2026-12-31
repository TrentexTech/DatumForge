using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class DraftForm : ModalDialog
{
    private readonly DraftTool[] _tools;
    private readonly DrawingCommandEngine _engine;
    private readonly List<Func<string>> _read = [];
    private string? _command;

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

    public DraftForm() : this(new DrawingCommandEngine(), "Drawing views", DraftCatalog.Views) { }

    internal DraftForm(DrawingCommandEngine engine, string title, DraftTool[] tools, string? operation = null, Guid? preferred = null)
    {
        InitializeComponent();
        _engine = engine;
        _tools = tools;
        _preferred = preferred;
        Heading.Text = title;
        AutomationProperties.SetName(this, title);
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
        if (tools == DraftCatalog.Views || tools == DraftCatalog.Remaining)
        {
            Operation.SelectionChanged += (_, _) => ShowInputs();
            ToolSearch.TextChanged += (_, _) => FilterTools();
            FilterTools();
        }
        else
        {
            Browser.IsVisible = ToolName.IsVisible = false;
            Body.ColumnDefinitions = new("0,282,*");
            Width = 900;
            Mode.IsVisible = tools.Length > 1;
            Mode.ItemsSource = tools.Select(t => t.Name).ToArray();
            Mode.SelectionChanged += (_, _) => ShowInputs();
        }
        Picker.SelectedItem = tools.FirstOrDefault(t => t.Code == operation)?.Name ?? tools[0].Name;
    }

    private Avalonia.Controls.Primitives.SelectingItemsControl Picker => Browser.IsVisible ? Operation : Mode;
    private DraftTool? SelectedTool => _tools.FirstOrDefault(tool => tool.Name == Picker.SelectedItem as string);

    private void FilterTools()
    {
        var query = ToolSearch.Text?.Trim() ?? "";
        var previous = SelectedTool;
        var matches = _tools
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
