using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DatumForge.App.Output;
using DatumForge.App.ViewModels;
using DatumForge.Core.Models;
using SkiaSharp;
using Bitmap = Avalonia.Media.Imaging.Bitmap;

namespace DatumForge.App.Views;

public partial class SheetOutputDialog : ModalDialog
{
    private MainViewModel.SheetOutput _editor = null!;
    private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly HashSet<Guid> _selected = [];
    private DrawingDocument[] _drawings = [];
    private DrawingView[] _views = [];
    private bool _loading;
    private double _zoom = 1;
    private Bitmap? _bitmap;
    private bool _confirmPrint;
    private string? _paperError;
    private string? _viewportError;
    protected override bool CanDismiss => IsEnabled;

    public SheetOutputDialog() => InitializeComponent();

    internal SheetOutputDialog(MainViewModel owner, ISheetPrinter? printer = null) : this()
    {
        _editor = new(owner);
        _printer = printer ?? new SheetPrinter();
        _drawings = _editor.Drawings.Values.ToArray();
        _selected.UnionWith(_editor.Sheets.Select(s => s.Id));
        ContextName.Text = PdfTitle.Text = _editor.Title;
        Author.Text = _editor.Author;
        Paper.ItemsSource = PaperSheet.Sizes.Keys.Append("Custom").ToArray();
        Orientation.ItemsSource = new[] { "Landscape", "Portrait" };
        SourceDrawing.ItemsSource = _drawings.Select(d => d.Name).ToArray();
        ColorMode.ItemsSource = Enum.GetNames<PaperColor>();
        ColorMode.SelectedIndex = 0;
        Range.ItemsSource = new[] { "Current sheet", "All sheets", "Selected sheets" };
        Range.SelectedIndex = 0;
        LoadPresets();
        LoadPage();
        PagePicker.SelectionChanged += (_, _) =>
        {
            if (_loading || PagePicker.SelectedIndex < 0) return;
            _editor.PageIndex = PagePicker.SelectedIndex;
            _editor.ViewIndex = 0;
            LoadPage();
        };
        ViewPicker.SelectionChanged += (_, _) =>
        {
            if (_loading || ViewPicker.SelectedIndex < 0) return;
            _editor.ViewIndex = ViewPicker.SelectedIndex;
            LoadViewport();
        };
        foreach (var input in new[] { SheetName, LeftMargin, RightMargin, TopMargin, BottomMargin, PaperWidth,
                     PaperHeight, DrawingNumber, Revision, Material })
            input.TextChanging += (_, _) => ChangePaper();
        Paper.SelectionChanged += (_, _) => ChangePaper();
        Orientation.SelectionChanged += (_, _) => ChangePaper();
        Frame.IsCheckedChanged += (_, _) => ChangePaper();
        foreach (var input in new[] { ViewX, ViewY, ViewWidth, ViewHeight, ViewScale, Rotation, CenterX, CenterY })
            input.TextChanging += (_, _) => ChangeViewport();
        AutoCenter.IsCheckedChanged += (_, _) => ChangeViewport();
        SourceDrawing.SelectionChanged += (_, _) =>
        {
            if (_loading || SourceDrawing.SelectedIndex < 0) return;
            Edit(() => _editor.UpdateViewport(_editor.View with
            {
                DrawingId = _drawings[SourceDrawing.SelectedIndex].Id,
                ViewId = null,
                HiddenLayers = [],
                AutoCenter = true
            }));
        };
        SourceView.SelectionChanged += (_, _) => ChangeViewport();
        Locked.IsCheckedChanged += (_, _) => Edit(() => _editor.UpdateViewport(_editor.View with { Locked = Locked.IsChecked == true }));
        Guides.IsCheckedChanged += (_, _) => QueuePreview();
        ColorMode.SelectionChanged += (_, _) => QueuePreview();
        Percent.TextChanging += (_, _) => QueuePreview();
        Range.SelectionChanged += (_, _) => { PageChecks.IsVisible = Range.SelectedIndex == 2; ResetPrint(); };
        Preset.SelectionChanged += (_, _) => LoadPreset();
        Printer.SelectionChanged += (_, _) => ResetPrint();
        Copies.TextChanging += (_, _) => ResetPrint();
        foreach (var tab in new[] { PaperTab, ViewTab, OutputTab })
            tab.IsCheckedChanged += (_, _) => Inspector.ScrollToHome();
        OutputTab.IsCheckedChanged += async (_, _) =>
        {
            if (OutputTab.IsChecked == true && Printer.ItemCount == 0) await LoadPrintersAsync();
        };
        _delay.Tick += (_, _) => RefreshPreview();
        PreviewArea.SizeChanged += (_, _) => SizePreview();
        Opened += (_, _) =>
        {
            Owner!.SizeChanged += ResizeDialog;
            FitDialog();
            RefreshPreview();
        };
        Closed += (_, _) =>
        {
            Owner!.SizeChanged -= ResizeDialog;
            _delay.Stop();
            _bitmap?.Dispose();
        };
    }

    private void ResizeDialog(object? sender, SizeChangedEventArgs e) => FitDialog();

    private void FitDialog()
    {
        Width = Math.Min(1130, Owner!.ClientSize.Width - 28);
        Height = Math.Min(730, Owner.ClientSize.Height - 28);
    }

    private void LoadPage()
    {
        _loading = true;
        _paperError = null;
        var page = _editor.Page;
        RefreshNames();
        SheetName.Text = page.Name;
        Paper.SelectedItem = page.Paper;
        Orientation.SelectedIndex = page.Landscape ? 0 : 1;
        CustomSize.IsVisible = page.Paper == "Custom";
        PaperWidth.Text = Format(page.Width);
        PaperHeight.Text = Format(page.Height);
        LeftMargin.Text = Format(page.Left);
        RightMargin.Text = Format(page.Right);
        TopMargin.Text = Format(page.Top);
        BottomMargin.Text = Format(page.Bottom);
        Frame.IsChecked = page.TitleBlock;
        DrawingNumber.Text = page.Number;
        Revision.Text = page.Revision;
        Material.Text = page.Material;
        RemovePage.IsEnabled = _editor.Sheets.Count > 1;
        _loading = false;
        LoadViewport();
    }

    private void RefreshNames()
    {
        PagePicker.ItemsSource = _editor.Sheets.Select((p, i) => $"{i + 1} · {p.Name}").ToArray();
        PagePicker.SelectedIndex = _editor.PageIndex;
        PageChecks.Children.Clear();
        PageChecks.IsVisible = Range.SelectedIndex == 2;
        foreach (var sheet in _editor.Sheets)
        {
            var check = new CheckBox { Content = sheet.Name, IsChecked = _selected.Contains(sheet.Id) };
            AutomationProperties.SetName(check, $"Include {sheet.Name}");
            check.IsCheckedChanged += (_, _) =>
            {
                if (check.IsChecked == true) _selected.Add(sheet.Id);
                else _selected.Remove(sheet.Id);
                ResetPrint();
            };
            PageChecks.Children.Add(check);
        }
    }

    private void LoadViewport()
    {
        _loading = true;
        _viewportError = null;
        var view = _editor.View;
        ViewPicker.ItemsSource = Enumerable.Range(1, _editor.Page.Viewports.Count).Select(i => $"Viewport {i}").ToArray();
        ViewPicker.SelectedIndex = _editor.ViewIndex;
        Locked.IsChecked = view.Locked;
        Split.IsEnabled = !view.Locked;
        RemoveView.IsEnabled = !view.Locked && _editor.Page.Viewports.Count > 1;
        SourceDrawing.SelectedIndex = Array.FindIndex(_drawings, d => d.Id == view.DrawingId);
        var source = _editor.Drawings.GetValueOrDefault(view.DrawingId);
        _views = source?.Views.Where(v => v.IsVisible).ToArray() ?? [];
        SourceView.ItemsSource = new[] { "Entire drawing" }.Concat(_views.Select(v => v.Name)).ToArray();
        SourceView.SelectedIndex = view.ViewId == null ? 0 : Array.FindIndex(_views, v => v.Id == view.ViewId) + 1;
        ViewScale.Text = view.Scale == 0 ? "Fit" : DrawingView.FormatScale(view.Scale);
        Rotation.Text = Format(view.Rotation);
        ViewX.Text = Format(view.X);
        ViewY.Text = Format(view.Y);
        ViewWidth.Text = Format(view.Width);
        ViewHeight.Text = Format(view.Height);
        AutoCenter.IsChecked = view.AutoCenter;
        CenterX.Text = Format(view.CenterX);
        CenterY.Text = Format(view.CenterY);
        LayerList.Children.Clear();
        foreach (var layer in source?.Layers ?? [])
        {
            var available = layer.IsVisible && layer.IsPrintable && layer.Opacity > 0;
            var check = new CheckBox
            {
                Content = layer.Name,
                Tag = layer.Id,
                IsChecked = available && !view.HiddenLayers.Contains(layer.Id),
                IsEnabled = available
            };
            AutomationProperties.SetName(check, $"Show layer {layer.Name}");
            if (!available) ToolTip.SetTip(check, "Enable visibility and printing in the drawing first.");
            check.IsCheckedChanged += (_, _) => ChangeViewport();
            LayerList.Children.Add(check);
        }
        _loading = false;
        QueuePreview();
    }

    private static string Format(double value) => value.ToString("G15", CultureInfo.CurrentCulture);
    private static double Parse(string? input, string name)
    {
        if (double.TryParse(input, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) ||
            double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            if (double.IsFinite(value)) return value;
        throw new InvalidDataException($"Enter a number for {name}.");
    }

    private static double Number(TextBox field) => Parse(field.Text, AutomationProperties.GetName(field) ?? "this field");

    private double ScaleValue()
    {
        var input = ViewScale.Text?.Trim() ?? "";
        if (input.Equals("Fit", StringComparison.OrdinalIgnoreCase)) return 0;
        var parts = input.Split(':');
        var n = Parse(parts[0], "scale");
        var d = parts.Length == 1 ? 1 : Parse(parts[1], "scale");
        if (parts.Length > 2 || n <= 0 || d <= 0) throw new InvalidDataException("Use Fit or a positive scale such as 1:2.");
        return n / d;
    }

    private void ChangePaper()
    {
        if (_loading) return;
        try
        {
            var old = _editor.Page;
            var landscape = Orientation.SelectedIndex == 0;
            var custom = Paper.SelectedItem as string == "Custom";
            CustomSize.IsVisible = custom;
            var w = custom ? Number(PaperWidth) : old.CustomWidth;
            var h = custom ? Number(PaperHeight) : old.CustomHeight;
            if (custom && old.Landscape == landscape && w != h) landscape = w > h;
            var page = old with
            {
                Name = SheetName.Text?.Trim() ?? "",
                Paper = (string)Paper.SelectedItem!,
                Landscape = landscape,
                CustomWidth = Math.Min(w, h),
                CustomHeight = Math.Max(w, h),
                Left = Number(LeftMargin),
                Right = Number(RightMargin),
                Top = Number(TopMargin),
                Bottom = Number(BottomMargin),
                TitleBlock = Frame.IsChecked == true,
                Material = Material.Text ?? "",
                Number = DrawingNumber.Text ?? "",
                Revision = Revision.Text ?? ""
            };
            _editor.UpdatePaper(page);
            _paperError = null;
            _loading = true;
            Orientation.SelectedIndex = landscape ? 0 : 1;
            if (page.Name != old.Name) RefreshNames();
            if (!custom || old.Landscape != landscape)
            {
                PaperWidth.Text = Format(page.Width);
                PaperHeight.Text = Format(page.Height);
            }
            _loading = false;
            LoadViewport();
        }
        catch (Exception ex) { ShowError(_paperError = ex.Message); }
    }

    private void ChangeViewport()
    {
        if (_loading || _editor.View.Locked) return;
        try
        {
            _editor.UpdateViewport(_editor.View with
            {
                X = Number(ViewX),
                Y = Number(ViewY),
                Width = Number(ViewWidth),
                Height = Number(ViewHeight),
                AutoCenter = AutoCenter.IsChecked == true,
                CenterX = Number(CenterX),
                CenterY = Number(CenterY),
                Rotation = Number(Rotation),
                Scale = ScaleValue(),
                ViewId = SourceView.SelectedIndex > 0 ? _views[SourceView.SelectedIndex - 1].Id : null,
                HiddenLayers = LayerList.Children.OfType<CheckBox>().Where(c => c.IsEnabled && c.IsChecked != true)
                    .Select(c => (Guid)c.Tag!).ToHashSet()
            });
            _viewportError = null;
            QueuePreview();
        }
        catch (Exception ex) { ShowError(_viewportError = ex.Message); }
    }

    private void Edit(Action change)
    {
        if (_loading) return;
        try { change(); LoadPage(); }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    private void Add_OnClick(object? sender, RoutedEventArgs e) => Edit(() =>
    {
        _editor.AddSheet();
        _selected.Add(_editor.Page.Id);
    });
    private void Remove_OnClick(object? sender, RoutedEventArgs e) => Edit(_editor.RemoveSheet);
    private void Split_OnClick(object? sender, RoutedEventArgs e) => Edit(_editor.AddViewport);
    private void RemoveView_OnClick(object? sender, RoutedEventArgs e) => Edit(_editor.RemoveViewport);
    private void Fill_OnClick(object? sender, RoutedEventArgs e) => Edit(() =>
    {
        var rect = _editor.Page.FullViewport(_editor.View.DrawingId);
        _editor.UpdateViewport(_editor.View with { X = rect.X, Y = rect.Y, Width = rect.Width, Height = rect.Height });
    });

    private void ZoomOut_OnClick(object? sender, RoutedEventArgs e) { _zoom = Math.Max(.5, _zoom / 1.5); SizePreview(); }
    private void ZoomIn_OnClick(object? sender, RoutedEventArgs e) { _zoom = Math.Min(6, _zoom * 1.5); SizePreview(); }
    private void Fit_OnClick(object? sender, RoutedEventArgs e) { _zoom = 1; SizePreview(); }

    private void SizePreview()
    {
        var page = _editor.Page;
        var factor = Math.Min((PreviewArea.Bounds.Width - 36) / page.Width, (PreviewArea.Bounds.Height - 36) / page.Height);
        if (factor <= 0) return;
        Preview.Width = page.Width * factor * _zoom;
        Preview.Height = page.Height * factor * _zoom;
    }

    private void ShowError(string message)
    {
        _delay.Stop();
        Problem.Text = message;
        ResetPrint();
    }

    private void QueuePreview()
    {
        if (_loading) return;
        ResetPrint();
        if ((_paperError ?? _viewportError) is { } problem) { ShowError(problem); return; }
        Problem.Text = Status.Text = null;
        _delay.Stop();
        _delay.Start();
    }

    private void RefreshPreview()
    {
        _delay.Stop();
        try
        {
            var sheet = _editor.Page;
            var percent = Number(Percent);
            using var scene = SheetScene.Create(sheet, _editor.Drawings, (PaperColor)ColorMode.SelectedIndex, percent);
            using var pixels = scene.Raster(1600 / Math.Max(sheet.Width, sheet.Height), Guides.IsChecked == true);
            using var data = pixels.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = data.AsStream();
            var previous = _bitmap;
            Preview.Source = _bitmap = new Bitmap(stream);
            previous?.Dispose();
            SizePreview();
            var scale = scene.Scales[_editor.ViewIndex];
            var label = scale == 0 ? "No printable geometry" : _editor.View.Scale == 0
                ? $"Fit ({scale * percent / 100:G4}×)" : DrawingView.FormatScale(scale * percent / 100);
            Summary.Text = $"{sheet.Width:G6} × {sheet.Height:G6} mm  ·  Viewport {_editor.ViewIndex + 1}  ·  {label}";
            Problem.Text = null;
        }
        catch (Exception ex)
        {
            Preview.Source = null;
            Summary.Text = null;
            ShowError(ex.Message);
        }
    }

    private void Apply_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!Ready()) return;
        try { _editor.Apply(); Close(); }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    private void Close_OnClick(object? sender, RoutedEventArgs e) => Close();
}
