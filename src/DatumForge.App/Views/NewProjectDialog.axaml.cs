using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DatumForge.App.ViewModels;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class NewProjectDialog : ModalDialog
{
    private readonly MainViewModel? _owner;
    protected override bool CanDismiss => IsEnabled;

    public NewProjectDialog() : this(null) { }

    public NewProjectDialog(MainViewModel? owner)
    {
        InitializeComponent();
        _owner = owner;
        var parent = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        const string baseName = "DatumForge Project";
        var name = baseName;
        for (var suffix = 2; parent.Length > 0 && Path.Exists(Path.Combine(parent, name)); suffix++)
            name = $"{baseName} {suffix}";
        ProjectName.Text = name;
        DrawingName.Text = "Drawing 1";
        Folder.Text = parent;
        var settings = new ProjectSettings();
        Units.ItemsSource = Enum.GetValues<DrawingUnits>();
        Units.SelectedItem = settings.DefaultUnits;
        GridSpacing.Text = settings.DefaultGridSpacing.ToString(CultureInfo.InvariantCulture);
        ShowGrid.IsChecked = settings.DefaultShowGrid;
        SnapToGrid.IsChecked = settings.DefaultSnapToGrid;

        foreach (var input in new[] { ProjectName, DrawingName, Folder, GridSpacing })
            input.TextChanged += (_, _) => ValidateInput(out _);
        Units.SelectionChanged += (_, _) => ValidateInput(out _);
        ValidateInput(out _);
        Opened += (_, _) =>
        {
            ProjectName.Focus();
            ProjectName.SelectAll();
        };
    }

    private string NameInput => ProjectName.Text?.Trim() ?? "";
    private string DrawingInput => DrawingName.Text?.Trim() ?? "";
    private string ParentInput => Folder.Text?.Trim() ?? "";

    private bool ValidateInput(out decimal spacing)
    {
        NameError.Text = ProjectStore.ProjectNameError(NameInput);
        DrawingError.Text = ProjectStore.DrawingNameError(DrawingInput);
        FolderError.Text = Path.IsPathFullyQualified(ParentInput) ? null : "Choose a folder or enter its full path.";
        Destination.Text = null;
        if (NameError.Text is null && FolderError.Text is null)
        {
            try
            {
                Destination.Text = Path.Combine(Path.GetFullPath(ParentInput), NameInput, NameInput + ProjectStore.ProjectExtension);
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
            {
                FolderError.Text = "Enter a valid folder path.";
            }
        }

        if (Units.SelectedItem is DrawingUnits units)
            SpacingLabel.Text = $"Grid spacing ({DimensionGeometry.UnitSymbol(units)})";
        var validSpacing = decimal.TryParse(GridSpacing.Text?.Replace(',', '.'), NumberStyles.Float,
            CultureInfo.InvariantCulture, out spacing) && spacing > 0;
        SpacingError.Text = validSpacing ? null : "Enter a spacing greater than zero.";
        CreateProject.IsEnabled = NameError.Text is null && DrawingError.Text is null && FolderError.Text is null
            && Units.SelectedItem is DrawingUnits && validSpacing;
        return CreateProject.IsEnabled;
    }

    private async void Browse_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Owner is null) return;
        try
        {
            var folders = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose a parent folder for the new project",
                AllowMultiple = false
            });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) Folder.Text = path;
        }
        catch (Exception exception) { FolderError.Text = exception.Message; }
    }

    private async void Create_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!IsEnabled || _owner is null || !ValidateInput(out var spacing)) return;
        var settings = new ProjectSettings
        {
            DefaultUnits = (DrawingUnits)Units.SelectedItem!,
            DefaultGridSpacing = (double)spacing,
            DefaultShowGrid = ShowGrid.IsChecked == true,
            DefaultSnapToGrid = SnapToGrid.IsChecked == true
        };
        IsEnabled = false;
        try
        {
            await _owner.CreateProjectInNewFolderAsync(ParentInput, NameInput, DrawingInput, settings);
        }
        catch (Exception exception)
        {
            IsEnabled = true;
            if (Path.Exists(Path.Combine(ParentInput, NameInput)))
            {
                NameError.Text = exception.Message;
                ProjectName.Focus();
                ProjectName.SelectAll();
            }
            else
            {
                FolderError.Text = exception.Message;
                Folder.Focus();
            }
            return;
        }
        IsEnabled = true;
        Close();
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
