using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using DatumForge.App.Controls;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App;

public partial class App : Application
{
    static App() => ToolTipInteraction.Register();

    internal ToolTipInteraction Tips { get; } = new();

    internal static void ApplyTheme(string theme)
    {
        if (Current is { } app)
            app.RequestedThemeVariant = theme == UserPreferences.LightTheme ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainViewModel(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
