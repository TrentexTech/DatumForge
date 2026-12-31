using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class ViewManagerDialog : ModalDialog
{
    internal sealed record Result(string Action, Guid? ViewId);
    private sealed record Row(DrawingView View)
    {
        public override string ToString() =>
            $"{View.Name}\n{View.DisplayScale}  ·  {View.RotationDegrees:G5}°  ·  {View.MemberIds.Length} objects  ·  {(View.IsVisible ? "Visible" : "Hidden")}";
    }

    private readonly DrawingCommandEngine _engine;
    private DrawingView? Current => (ViewList.SelectedItem as Row)?.View;

    public ViewManagerDialog() : this(new DrawingCommandEngine(new DrawingDocument())) { }

    public ViewManagerDialog(DrawingCommandEngine engine)
    {
        InitializeComponent();
        _engine = engine;
        PreviewCanvas.Layout = new() { GridOpacity = .12 };
        PreviewCanvas.SizeChanged += (_, _) => PreviewCanvas.Navigate("ZoomAll");
        ViewList.SelectionChanged += (_, _) => Preview();
        Search.TextChanged += (_, _) => Filter(Current?.Id);
        Filter(engine.Drawing!.Views.FirstOrDefault(v => v.MemberIds.Any(engine.Selection.Contains))?.Id);
    }

    private void Filter(Guid? preferred)
    {
        var views = _engine.Drawing!.Views;
        var rows = views.Where(v => v.Name.Contains(Search.Text?.Trim() ?? "", StringComparison.OrdinalIgnoreCase))
            .OrderBy(v => v.Name).Select(v => new Row(v)).ToArray();
        CountLabel.Text = $"{rows.Length} of {views.Count} views";
        ViewList.ItemsSource = rows;
        ViewList.SelectedItem = rows.FirstOrDefault(r => r.View.Id == preferred) ?? rows.FirstOrDefault();
        if (rows.Length == 0) Preview();
    }

    private void Preview()
    {
        var drawing = _engine.Drawing!;
        Create.IsEnabled = _engine.Selection.Count > 0;
        Toggle.IsEnabled = Current != null;
        Toggle.Content = Current?.IsVisible == false ? "Show" : "Hide";
        Feedback.Text = "Visibility changes apply immediately and can be undone.";
        Edit.IsEnabled = SelectMembers.IsEnabled = Locate.IsEnabled = false;
        if (Current is not { } view)
        {
            Summary.Text = drawing.Views.Count == 0 ? "Select objects on the sheet to create a view." : "No matching views";
            PreviewCanvas.Drawing = null;
            return;
        }
        var members = view.Members(drawing).Select(e => e.Clone()).ToList();
        var visible = drawing.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        Edit.IsEnabled = SelectMembers.IsEnabled = Locate.IsEnabled = view.IsVisible && members.Any(e => visible.Contains(e.LayerId));
        if (!Locate.IsEnabled) Feedback.Text = view.IsVisible ? "Show a member layer to select this view." : "Show the view to locate or edit it.";
        Summary.Text = $"{view.Name}  ·  Origin ({view.Origin?.X:G6}, {view.Origin?.Y:G6})";
        var shown = view with { IsVisible = true };
        foreach (var member in members) member.View = shown;
        var layers = drawing.Layers.Select(l => l.Clone()).ToList();
        foreach (var layer in layers) layer.IsVisible = true;
        PreviewCanvas.Drawing = new DrawingDocument
        {
            Units = drawing.Units,
            DimensionStyle = drawing.DimensionStyle,
            LetteringFont = drawing.LetteringFont,
            Layers = layers,
            Entities = members
        };
        PreviewCanvas.Navigate("ZoomAll");
    }

    private void Toggle_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Current is not { } view) return;
        var command = view.IsVisible ? "HIDEVIEW" : "SHOWVIEW";
        var result = _engine.Execute($"DRAFT {command} \"{view.Name.Replace("\"", "\"\"")}\"");
        if (result.Success) Filter(view.Id);
        Feedback.Text = result.Message;
    }

    private void Action_OnClick(object? sender, RoutedEventArgs e) =>
        Close(new Result(((Button)sender!).Name!, sender == Create ? null : Current?.Id));

    private void Fit_OnClick(object? sender, RoutedEventArgs e) => PreviewCanvas.Navigate("ZoomAll");
    private void Close_OnClick(object? sender, RoutedEventArgs e) => Close();
}
