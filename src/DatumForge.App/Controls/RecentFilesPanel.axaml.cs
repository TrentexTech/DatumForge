using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DatumForge.App.ViewModels;

namespace DatumForge.App.Controls;

public partial class RecentFilesPanel : UserControl
{
    public RecentFilesPanel()
    {
        InitializeComponent();
        SearchBox.AddHandler(KeyDownEvent, Search_OnKeyDown, RoutingStrategies.Tunnel);
    }

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void ClearSearch_OnClick(object? sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void Search_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || DataContext is not MainViewModel owner) return;
        if (e.Key == Key.Escape && owner.HasRecentSearch)
        {
            SearchBox.Clear();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && owner.VisibleRecentFiles.FirstOrDefault() is { } first)
        {
            if (owner.OpenWelcomeFileCommand.CanExecute(first)) owner.OpenWelcomeFileCommand.Execute(first);
            e.Handled = true;
        }
    }
}
