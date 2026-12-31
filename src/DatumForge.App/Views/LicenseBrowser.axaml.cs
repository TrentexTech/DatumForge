using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DatumForge.App.ViewModels;

namespace DatumForge.App.Views;

public partial class LicenseBrowser : UserControl
{
    private Button? _openedFrom;
    private bool _showingNotices;

    public LicenseBrowser()
    {
        InitializeComponent();
        ResourcesList.ItemsSource = LicenseEntry.All;
    }

    internal void FocusSearch()
    {
        ShowList();
        LicenseSearch.Focus();
        LicenseSearch.SelectAll();
    }

    private void Search_OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        var query = LicenseSearch.Text?.Trim() ?? "";
        var matches = LicenseEntry.All.Where(entry => entry.Matches(query)).ToArray();
        ResourcesList.ItemsSource = matches;
        NoMatches.IsVisible = matches.Length == 0;
        ClearFilter.IsVisible = !string.IsNullOrEmpty(LicenseSearch.Text);
        ResultsScroll.ScrollToHome();
    }

    private void ClearFilter_OnClick(object? sender, RoutedEventArgs e)
    {
        LicenseSearch.Clear();
        LicenseSearch.Focus();
    }

    private void Open_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LicenseEntry entry } button) return;
        _openedFrom = button;
        Reader.DataContext = entry;
        Catalog.IsVisible = false;
        Reader.IsVisible = true;
        ShowDocument(entry, false);
        BackToList.Focus();
    }

    private void ShowDocument(LicenseEntry entry, bool notices)
    {
        _showingNotices = notices;
        DocumentTitle.Text = $"{entry.Version}   ·   {(notices ? "Third-party notices" : entry.License)}";
        DocumentText.Text = entry.ReadText(notices);
        DocumentText.CaretIndex = DocumentText.SelectionStart = DocumentText.SelectionEnd = 0;
        DocumentText.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault()?.ScrollToHome();
        SwitchDocument.Content = notices ? "View license" : "View notices";
        CopyText.Content = "Copy text";
    }

    private void Switch_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Reader.DataContext is LicenseEntry entry) ShowDocument(entry, !_showingNotices);
    }

    private void ShowList()
    {
        Reader.IsVisible = false;
        Reader.DataContext = null;
        DocumentText.Text = null;
        Catalog.IsVisible = true;
    }

    private void Back_OnClick(object? sender, RoutedEventArgs e)
    {
        ShowList();
        _openedFrom?.Focus();
    }

    private async void Copy_OnClick(object? sender, RoutedEventArgs e)
    {
        var text = DocumentText.Text;
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
                if (DocumentText.Text == text) CopyText.Content = "Copied";
                return;
            }
        }
        catch (Exception) { /* Leave the text selected for manual copying. */ }
        if (DocumentText.Text != text) return;
        DocumentText.Focus();
        DocumentText.SelectAll();
        CopyText.Content = "Retry copy";
    }
}
