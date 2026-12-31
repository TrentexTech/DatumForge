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
    private protected readonly Dictionary<string, Control> Inputs = [];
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
        PreviewCanvas.AddHandler(PointerPressedEvent, (_, _) => _manual = true, RoutingStrategies.Tunnel);
        if (tools == DraftCatalog.Views)
        {
            Operation.SelectionChanged += (_, _) => ShowInputs();
            ToolSearch.TextChanged += (_, _) => FilterTools();
            FilterTools();
        }
        else
        {
            Browser.IsVisible = ToolName.IsVisible = false;
            Body.ColumnDefinitions = new("0,296,*");
            Body.ColumnSpacing = 0;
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
        Inputs.Clear();
        Parameters.ScrollToHome();
        if (SelectedTool is not { } tool)
        {
            ViewSource.IsVisible = false;
            ToolName.Text = "No matching tool";
            Hint.Text = "Try another name or command.";
            ApplyDraft.IsEnabled = false;
            PreviewCanvas.Drawing = null;
            FocusPreview.IsEnabled = false;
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
                AddField(field, combo);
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
                input = combo;
            }
            else
            {
                var box = new TextBox { Text = field.Value, Classes = { "form" } };
                box.TextChanged += (_, _) => Refresh();
                input = box;
            }
            AddField(field, input);
        }
        Refresh();

        void AddField(DraftField field, Control input)
        {
            Inputs.Add(field.Name, input);
            AutomationProperties.SetName(input, field.Name);
            if (field.Section != null)
                Fields.Children.Add(new TextBlock { Text = field.Section, Classes = { "dialog-caption" } });
            var cell = new StackPanel
            {
                Classes = { "form-field" },
                Children = { new TextBlock { Text = field.Name, Classes = { "field-label" } }, input }
            };
            if (field.BesidePrevious)
            {
                var previous = Fields.Children[^1];
                Fields.Children.RemoveAt(Fields.Children.Count - 1);
                Grid.SetColumn(cell, 1);
                Fields.Children.Add(new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 10, Children = { previous, cell } });
            }
            else Fields.Children.Add(cell);
        }
    }

    private void Refresh()
    {
        if (_engine.Drawing is not { } drawing || SelectedTool is not { } tool) return;
        string Value(DraftField field) => Inputs[field.Name] switch
        {
            TextBox box => box.Text?.Trim() ?? "",
            ComboBox combo => combo.SelectedItem?.ToString() ?? "",
            _ => throw new InvalidOperationException()
        };
        var args = tool.Fields.Select(field => "\"" + Value(field).Replace("\"", "\"\"") + "\"");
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
        FocusPreview.IsEnabled = result.Success && _focus.Length > 0;
        if (!_manual) Fit();
    }

    private protected virtual Guid[] FocusIds(Guid[] selection) => selection;

    private void Fit()
    {
        if (_fitSelection) PreviewCanvas.FitPreview(FocusIds(_focus));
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
        if (ValidatedCommand() is { } command) Close(command);
    }

    private protected string? ValidatedCommand()
    {
        Refresh();
        return _command;
    }
}
