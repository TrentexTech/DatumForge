using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class ObjectBrowserDialog : ModalDialog
{
    internal sealed record Result(string Action, Guid[] Ids);
    private sealed record Row(DrawingEntity Entity, string Id, string Layer)
    {
        public override string ToString()
        {
            var detail = Entity.Kind switch
            {
                EntityKind.Dimension => $" {Entity.DimensionKind}",
                EntityKind.Circle => $" Ø{2 * Entity.Radius:G6}",
                _ => ""
            };
            var status = Entity.Attachment != null ? " · Linked" : Entity.Kind is EntityKind.Dimension or EntityKind.Leader ? " · Free" : "";
            if (Entity.Marker is { } marker) status += $" · {marker.Kind} {marker.Letter} marker";
            if (Entity.IsReference) status += " · REF";
            return $"{Id}  {Entity.Kind}{detail}{status}\n{Layer}  ·  {Entity.View?.Name ?? "Sheet"}  {Entity.Text}";
        }
    }

    private readonly DrawingDocument _drawing;
    private readonly Dictionary<Guid, Row> _rows;
    private Guid[] _sources = [];
    private bool _changing;
    private Guid[] Selected => Objects.SelectedItems!.Cast<Row>().Select(r => r.Entity.Id).ToArray();

    public ObjectBrowserDialog() : this(new DrawingCommandEngine(new DrawingDocument())) { }

    public ObjectBrowserDialog(DrawingCommandEngine engine)
    {
        InitializeComponent();
        _drawing = engine.Drawing!;
        var layers = _drawing.Layers.Where(l => l.IsVisible).ToDictionary(l => l.Id, l => l.Name);
        _rows = _drawing.Entities.Select((entity, index) => (entity, index))
            .Where(item => item.entity.IsViewVisible && layers.ContainsKey(item.entity.LayerId))
            .ToDictionary(item => item.entity.Id, item => new Row(item.entity, $"#{item.index + 1:D3}", layers[item.entity.LayerId]));
        PreviewCanvas.Layout = new() { GridOpacity = .12 };
        PreviewCanvas.SizeChanged += (_, _) => Fit();
        Objects.SelectionChanged += (_, _) => { if (!_changing) Preview(); };
        Search.TextChanged += (_, _) => Filter(Selected);
        Filter(engine.Selection);
    }

    private void Filter(IEnumerable<Guid> selection)
    {
        var words = (Search.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var ids = selection.ToHashSet();
        _changing = true;
        var rows = _rows.Values.Where(r => words.All(w => r.ToString().Contains(w, StringComparison.OrdinalIgnoreCase))).ToArray();
        Objects.ItemsSource = rows;
        Objects.SelectedItems = rows.Where(r => ids.Contains(r.Entity.Id)).ToList();
        _changing = false;
        Preview();
    }

    private void Preview()
    {
        var selected = Selected.ToHashSet();
        Summary.Text = $"{Objects.ItemCount} matches  ·  {selected.Count} selected";
        Locate.IsEnabled = SelectObjects.IsEnabled = selected.Count != 0;
        var preview = new DrawingDocument
        {
            Units = _drawing.Units,
            DimensionStyle = _drawing.DimensionStyle,
            LetteringFont = _drawing.LetteringFont,
            Layers = _drawing.Layers.Select(l => l.Clone()).ToList(),
            Entities = _rows.Values.Select(r => r.Entity.Clone()).ToList()
        };
        var targets = preview.Entities.Where(e => selected.Contains(e.Id)).ToArray();
        Unlink.IsEnabled = targets.Any(e => e.Attachment != null);
        Link.IsEnabled = false;
        Feedback.Text = "Ctrl-click to combine objects. Select a dimension to check for matching geometry.";
        var proposed = false;
        if (targets.Any(e => e.Kind is EntityKind.Dimension or EntityKind.Leader))
        {
            var session = new DrawingCommandEngine(preview);
            session.SetSelection(selected);
            var result = session.Execute("DRAFT LINK");
            Link.IsEnabled = result.Success;
            proposed = result.Success && result.Effect == CommandEffect.Properties;
            Feedback.Text = proposed ? "Check the proposed sources, then choose Link to apply." : result.Message;
        }
        _sources = targets.SelectMany(e => e.Attachment?.Sources() ?? []).Distinct().ToArray();
        SelectSources.IsEnabled = _sources.Any(_rows.ContainsKey);
        var labels = _sources.Take(12).Select(id => _rows.TryGetValue(id, out var row) ? row.Id : "hidden or missing");
        Sources.Text = $"Cyan · selection     Gold · {(proposed ? "proposed" : "current")} sources  {string.Join(", ", labels)}";
        var accent = new DrawingLayer { Color = "#38BDD0" };
        var gold = new DrawingLayer { Color = "#F5BC53" };
        preview.Layers.AddRange([accent, gold]);
        var sources = _sources.ToHashSet();
        foreach (var e in preview.Entities)
            if (sources.Contains(e.Id)) e.LayerId = gold.Id;
            else if (selected.Contains(e.Id)) e.LayerId = accent.Id;
        PreviewCanvas.Drawing = preview;
        Fit();
    }

    private void Fit() => PreviewCanvas.FitPreview([.. Selected, .. _sources]);
    private void Fit_OnClick(object? sender, RoutedEventArgs e) => PreviewCanvas.Navigate("ZoomAll");
    private void Sources_OnClick(object? sender, RoutedEventArgs e)
    {
        Search.Text = "";
        Filter(_sources);
    }
    private void All_OnClick(object? sender, RoutedEventArgs e) => Objects.SelectAll();
    private void Clear_OnClick(object? sender, RoutedEventArgs e) => Objects.UnselectAll();
    private void Action_OnClick(object? sender, RoutedEventArgs e) => Close(new Result(((Button)sender!).Name!, Selected));
    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
