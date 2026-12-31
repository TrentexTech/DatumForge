using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DatumForge.App.Output;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class SheetOutputDialog
{
    private ISheetPrinter _printer = null!;
    private bool _discovering;
    private string? _preferredPrinter;
    internal Func<string, Task<string?>>? PickPdfAsync { get; set; }

    private bool Ready()
    {
        if (_delay.IsEnabled) RefreshPreview();
        return string.IsNullOrEmpty(Problem.Text);
    }

    private void ResetPrint()
    {
        _confirmPrint = false;
        Print.Content = "Print…";
    }

    private async Task LoadPrintersAsync()
    {
        if (_discovering) return;
        _discovering = true;
        PrinterHint.Text = "Checking installed printers…";
        try
        {
            var names = await _printer.PrintersAsync();
            Printer.ItemsSource = names;
            Printer.SelectedItem = _preferredPrinter;
            PrinterHint.Text = names.Length == 0 ? "No printers found. PDF export is available."
                : "Choose a printer. Check the paper size and hardware margins before printing.";
        }
        catch (Exception ex) { PrinterHint.Text = $"Cannot list printers. {ex.Message}"; }
        finally { _discovering = false; }
    }

    private void LoadPresets()
    {
        Preset.ItemsSource = _editor.Presets.Select(p => p.Name).ToArray();
        Preset.IsEnabled = _editor.Presets.Count != 0;
    }

    private void LoadPreset()
    {
        if (_editor.Presets.ElementAtOrDefault(Preset.SelectedIndex) is not { } preset) return;
        PresetName.Text = preset.Name;
        _preferredPrinter = preset.Printer;
        Printer.SelectedItem = preset.Printer;
        ColorMode.SelectedIndex = (int)preset.Color;
        Percent.Text = Format(preset.Percent);
        Copies.Text = preset.Copies.ToString();
        Layers.IsChecked = preset.PdfLayers;
        QueuePreview();
    }

    private PrintPreset Settings(bool needCopies)
    {
        var count = needCopies ? Number(Copies) : 1;
        if (count is < 1 or > 999 || count != Math.Truncate(count)) throw new InvalidDataException("Enter 1–999 whole copies.");
        return new(PresetName.Text?.Trim() ?? "", Printer.SelectedItem as string ?? "", (PaperColor)ColorMode.SelectedIndex,
            Number(Percent), (int)count, Layers.IsChecked == true);
    }

    private async void SavePreset_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var preset = Settings(true);
            IsEnabled = false;
            await _editor.SavePresetAsync(preset);
            LoadPresets();
            Preset.SelectedIndex = 0;
            Status.Text = $"Saved preset {preset.Name}";
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { IsEnabled = true; }
    }

    private List<PaperSheet> Selection() => Range.SelectedIndex switch
    {
        1 => _editor.Sheets,
        2 => _editor.Sheets.Where(s => _selected.Contains(s.Id)).ToList(),
        _ => [_editor.Page]
    };

    private async Task<string?> PickPathAsync(string name)
    {
        if (PickPdfAsync != null) return await PickPdfAsync(name);
        using var file = await Owner!.StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Export sheets as PDF",
            SuggestedFileName = name,
            DefaultExtension = "pdf",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("PDF document") { Patterns = ["*.pdf"] }]
        });
        if (file == null) return null;
        return file.TryGetLocalPath() ?? throw new IOException("Choose a local PDF file.");
    }

    private async void Export_OnClick(object? sender, RoutedEventArgs e) => await RunAsync(false);
    private async void Print_OnClick(object? sender, RoutedEventArgs e) => await RunAsync(true);

    private async Task RunAsync(bool print)
    {
        if (!Ready()) return;
        try
        {
            var pages = Selection();
            if (pages.Count == 0) throw new InvalidOperationException("Select at least one sheet on the Output tab.");
            var count = pages.Count == 1 ? "1 sheet" : $"{pages.Count} sheets";
            var preset = Settings(print);
            if (print && !_confirmPrint)
            {
                OutputTab.IsChecked = true;
                Printer.BringIntoView();
                if (preset.Printer.Length == 0)
                {
                    Status.Text = "Select a printer on the Output tab.";
                    Printer.Focus();
                    return;
                }
                Status.Text = $"{count} × {preset.Copies} to {preset.Printer}";
                Print.Content = "Confirm print";
                _confirmPrint = true;
                return;
            }

            ResetPrint();
            IsEnabled = false;
            var details = new PdfDetails(PdfTitle.Text ?? "", Author.Text ?? "", Subject.Text ?? "", preset.PdfLayers);
            string? path = null;
            if (!print)
            {
                var name = pages.Count == 1 ? pages[0].Name : _editor.Title;
                path = await PickPathAsync(Infrastructure.Persistence.ProjectStore.SafeFileName(name) + ".pdf");
                if (path == null) { Status.Text = "Export cancelled."; return; }
            }
            Status.Text = print ? "Preparing print job…" : "Writing PDF…";
            await _editor.OutputAsync(pages, preset, details, path, _printer);
            Status.Text = print ? $"Submitted {count} to {preset.Printer}" :
                $"Exported {count} to {Path.GetFileName(path)}";
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { IsEnabled = true; }
    }
}
