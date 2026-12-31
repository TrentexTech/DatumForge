using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DatumForge.App.ViewModels;
using DatumForge.Core.Editing;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class DrawingTemplatesDialog : ModalDialog
{
    private readonly MainViewModel _model = null!;
    private int _request;
    private TemplateChoice? Selected => Library.SelectedItem as TemplateChoice;
    internal DrawingTemplate? Selection { get; private set; }
    internal Func<Task<string?>>? PickTemplateAsync { get; set; }

    public DrawingTemplatesDialog() => InitializeComponent();

    public DrawingTemplatesDialog(MainViewModel model) : this()
    {
        _model = model;
        if (model.HasProject) UseTemplate.Content = "Continue…";
        Library.SelectionChanged += async (_, _) => await PreviewAsync();
        PreviewCanvas.SizeChanged += (_, _) => FitPreview();
        Opened += (_, _) =>
        {
            Refresh(model.DefaultTemplate);
            Library.Focus();
        };
        Closed += (_, _) => _request++;
    }

    private void Refresh(TemplateChoice selected)
    {
        Library.ItemsSource = _model.DrawingTemplates;
        Library.SelectedItem = selected;
        Library.ScrollIntoView(selected);
    }

    private void UpdateActions()
    {
        var current = _model.DefaultTemplate;
        DefaultName.Text = $"Default · {current.Name}";
        MakeDefault.IsEnabled = UseTemplate.IsEnabled && Selected != current;
        Forget.IsVisible = Selected?.IsFile == true;
    }

    private async Task PreviewAsync()
    {
        var request = ++_request;
        Selection = null;
        PreviewCanvas.Drawing = null;
        UseTemplate.IsEnabled = Fit.IsEnabled = false;
        Description.Text = Layers.Text = Feedback.Text = Summary.Text = Source.Text = "";
        UpdateActions();
        if (Selected is not { } choice) return;
        Source.Text = choice.IsFile ? choice.Key : "Built in";
        Summary.Text = "Loading…";
        try
        {
            var template = await _model.ReadTemplateAsync(choice);
            if (request != _request) return;
            Selection = template;
            if (template == null)
            {
                Summary.Text = "Blank drawing";
                Description.Text = "Start with Layer 0 and your drawing preferences. Project drawings use the project’s units and grid defaults.";
                PreviewCanvas.Layout = new();
            }
            else
            {
                var drawing = template.Drawing;
                var layout = drawing.ModelLayout!;
                var grid = layout.ShowGrid ? $"Grid {layout.GridSpacing:g}" : "Grid off";
                var count = drawing.Entities.Count;
                Summary.Text = $"{drawing.Units} · {grid} · {count} {(count == 1 ? "object" : "objects")}";
                Description.Text = template.Description;
                Layers.Text = $"Layers · {string.Join(", ", drawing.Layers.Select(layer => layer.Name))}";
                var preview = layout.CopyForModel(drawing.Id);
                if (count == 0) preview.Zoom = Math.Clamp(25 / layout.GridSpacing,
                    ViewportNavigation.MinimumZoom, ViewportNavigation.MaximumZoom);
                PreviewCanvas.Layout = preview;
                PreviewCanvas.Drawing = drawing;
                Fit.IsEnabled = count > 0;
                FitPreview();
            }
            UseTemplate.IsEnabled = true;
            UpdateActions();
        }
        catch (Exception ex)
        {
            if (request != _request) return;
            Summary.Text = "Template unavailable";
            Feedback.Text = ex.Message;
        }
    }

    private async void Browse_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var path = await (PickTemplateAsync?.Invoke() ?? PickFileAsync());
            if (path == null || Owner == null) return;
            Refresh(_model.RememberTemplate(path));
        }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }

    private async Task<string?> PickFileAsync()
    {
        var files = await Owner!.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Add a drawing template",
            FileTypeFilter = [new FilePickerFileType("DatumForge drawing template")
                { Patterns = [$"*{ProjectStore.TemplateExtension}"] }]
        });
        using var file = files.FirstOrDefault();
        return file?.TryGetLocalPath();
    }

    private void Default_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Selected is not { } choice) return;
        try
        {
            _model.SetDefaultTemplate(choice);
            UpdateActions();
        }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }

    private void Forget_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Selected is not { } choice) return;
        try
        {
            _model.ForgetTemplate(choice);
            Refresh(_model.DefaultTemplate);
        }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }

    private void FitPreview()
    {
        if (PreviewCanvas.Drawing?.Entities.Count > 0) PreviewCanvas.Navigate("ZoomAll");
    }

    private void Fit_OnClick(object? sender, RoutedEventArgs e) => FitPreview();
    private void Use_OnClick(object? sender, RoutedEventArgs e) => Close(true);
    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
