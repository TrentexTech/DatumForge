using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using DatumForge.App.Mcp;
using DatumForge.App.ViewModels;

namespace DatumForge.App.Views;

public partial class SettingsWindow : ModalDialog
{
    private ShortcutItemViewModel? _capturingShortcut;

    public SettingsWindow()
    {
        InitializeComponent();
        // Enumerate installed families only if the typography page is opened.
        TypographyPage.PropertyChanged += (_, e) =>
        {
            if (e.Property == ListBoxItem.IsSelectedProperty && TypographyPage.IsSelected)
                FontSettings.ItemsSource ??= ViewModel.CreateFontSettings();
        };
        McpConfiguration.Text = LocalMcpHost.ClientConfiguration();
        Opened += (_, _) =>
        {
            Owner!.Deactivated += OwnerDeactivated;
            McpControls.DataContext = Owner.McpSession;
            McpControls.IsEnabled = McpControls.DataContext is not null;
        };
        Closed += (_, _) =>
        {
            Owner!.Deactivated -= OwnerDeactivated;
            StopCapturing();
            (McpControls.DataContext as LocalMcpSession)?.ClearUnusedPermissions();
            McpControls.DataContext = null;
        };
        AddHandler(KeyDownEvent, SettingsWindow_OnKeyDown, RoutingStrategies.Tunnel);
    }

    protected override bool CanDismiss => DataContext is not SettingsViewModel { IsSaving: true };
    private void OwnerDeactivated(object? sender, EventArgs e) => StopCapturing();

    public SettingsWindow(MainViewModel mainViewModel) : this()
    {
        var settings = new SettingsViewModel(mainViewModel);
        DataContext = settings;
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.Theme)) App.ApplyTheme(settings.Theme);
        };
        // Restore the persisted theme on every exit, including outside clicks.
        Closed += (_, _) => App.ApplyTheme(mainViewModel.UserSettings.Preferences.Theme);
    }

    private SettingsViewModel ViewModel => (SettingsViewModel)DataContext!;

    private void McpToggle_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Owner is not MainWindow window) return;
        if (window.McpSession.IsRunning) window.McpSession.Stop();
        else _ = window.McpSession.StartAsync(window);
    }

    private async void CopyMcpConfiguration_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (Owner?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(McpConfiguration.Text!);
                CopyMcpConfiguration.Content = "Copied";
                return;
            }
        }
        catch (Exception) { /* The system clipboard can be unavailable or busy. */ }
        McpConfiguration.Focus();
        McpConfiguration.SelectAll();
        CopyMcpConfiguration.Content = "Retry copy";
    }

    private void Shortcut_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ShortcutItemViewModel shortcut } button) return;
        var alreadyCapturing = shortcut.IsCapturing;
        StopCapturing();
        if (alreadyCapturing) return;
        button.Focus();
        _capturingShortcut = shortcut;
        shortcut.IsCapturing = true;
    }

    private void Shortcut_OnLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext == _capturingShortcut) StopCapturing();
    }

    private void SettingsWindow_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_capturingShortcut is null)
        {
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
            {
                if (LicensesPage.IsSelected) Licenses.FocusSearch();
                else
                {
                    ShortcutsPage.IsSelected = true;
                    SearchBox.Focus();
                    SearchBox.SelectAll();
                }
                e.Handled = true;
            }
            return;
        }
        e.Handled = true;

        if (e.Key == Key.Escape)
        {
            StopCapturing();
            return;
        }

        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Delete or Key.Back)
        {
            _capturingShortcut.Gesture = string.Empty;
            StopCapturing();
            return;
        }

        if (IsModifierKey(e.Key)) return;

        _capturingShortcut.Gesture = new KeyGesture(e.Key, e.KeyModifiers).ToString();
        StopCapturing();
    }

    private async void Save_OnClick(object? sender, RoutedEventArgs e)
    {
        StopCapturing();
        if (!await ViewModel.SaveAsync()) return;
        AppFonts.Apply(ViewModel.Typography);
        Close(true);
    }

    private void ResetShortcut_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ShortcutItemViewModel shortcut }) shortcut.Reset();
    }

    private void ClearSearch_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.SearchText = "";
        SearchBox.Focus();
    }

    private void ResetKeyBindings_OnClick(object? sender, RoutedEventArgs e)
    {
        StopCapturing();
        ViewModel.ResetKeyBindings();
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private void StopCapturing()
    {
        if (_capturingShortcut is not null) _capturingShortcut.IsCapturing = false;
        _capturingShortcut = null;
    }

    private static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftShift or Key.RightShift or
        Key.LeftAlt or Key.RightAlt or
        Key.LWin or Key.RWin;
}
