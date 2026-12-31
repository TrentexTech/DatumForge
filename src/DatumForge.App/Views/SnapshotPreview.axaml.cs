using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class SnapshotPreview : UserControl
{
    private IReadOnlyList<DrawingDocument> _documents = [];

    public SnapshotPreview()
    {
        InitializeComponent();
        Canvas.Layout = new() { ShowGrid = false };
        Drawings.SelectionChanged += (_, _) => Refresh();
        Canvas.SizeChanged += (_, _) => Fit();
    }

    internal void ShowSnapshot(DocumentSnapshot? snapshot, Guid? preferred = null)
    {
        _documents = snapshot?.Drawings ?? [];
        Drawings.ItemsSource = _documents.Select(d => d.Name).ToArray();
        Drawings.SelectedIndex = _documents.Count == 0 ? -1 : Math.Max(0, _documents.ToList().FindIndex(d => d.Id == preferred));
        Refresh();
    }

    private void Refresh()
    {
        Canvas.Drawing = _documents.ElementAtOrDefault(Drawings.SelectedIndex);
        Summary.Text = Canvas.Drawing is { } d ? $"{d.Entities.Count} objects · {d.Layers.Count} layers · {d.Units}" : "";
        Fit();
    }

    private void Fit()
    {
        if (Canvas.Drawing != null && Canvas.Bounds.Width > 0) Canvas.Navigate("ZoomAll");
    }

    private void Fit_OnClick(object? sender, RoutedEventArgs e) => Fit();
}
