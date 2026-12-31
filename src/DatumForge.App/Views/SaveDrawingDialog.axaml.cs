using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DatumForge.App.ViewModels;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class SaveDrawingDialog : ModalDialog
{
    private readonly MainViewModel? _owner;
    private readonly bool _template;
    private readonly string _extension = ProjectStore.DrawingExtension;
    private bool _saving;
    private string? _replacePath;
    protected override bool CanDismiss => !_saving;

    public SaveDrawingDialog() => InitializeComponent();

    public SaveDrawingDialog(MainViewModel owner, DrawingTabViewModel tab, bool template = false) : this()
    {
        _owner = owner;
        _template = template;
        if (template)
        {
            _extension = ProjectStore.TemplateExtension;
            TemplateFields.IsVisible = true;
            SaveFile.Content = "Save template";
            AutomationProperties.SetName(this, "Save as template");
            ReplaceTemplate.IsCheckedChanged += (_, _) => ValidateInput();
        }
        Heading.Text = template ? "Save as template" : $"Save {tab.Name} as";
        FileName.Text = tab.Name + _extension;
        Folder.Text = template ? Path.Combine(owner.UserDataDirectory, "Templates")
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        FileName.TextChanged += (_, _) => ValidateInput();
        Folder.TextChanged += (_, _) => ValidateInput();
        ValidateInput();
        Opened += (_, _) =>
        {
            FileName.Focus();
            FileName.SelectionStart = 0;
            FileName.SelectionEnd = tab.Name.Length;
        };
    }

    private string? ValidateInput()
    {
        var name = FileName.Text?.Trim() ?? "";
        if (name.EndsWith(_extension, StringComparison.OrdinalIgnoreCase))
            name = name[..^_extension.Length].TrimEnd();
        var nameError = ProjectStore.StandaloneNameError(name);
        var folder = Folder.Text?.Trim() ?? "";
        var folderError = Path.IsPathFullyQualified(folder) ? null : "Choose a folder or enter its full path.";
        NameError.Text = nameError;
        Feedback.Text = folderError;
        var valid = nameError is null && folderError is null;
        var path = valid ? Path.Combine(folder, name + _extension) : null;
        if (_template)
        {
            var existing = File.Exists(path) ? path : null;
            if (_replacePath != existing)
            {
                _replacePath = existing;
                ReplaceTemplate.IsVisible = existing != null;
                ReplaceTemplate.IsChecked = false;
            }
            if (existing != null && ReplaceTemplate.IsChecked != true) valid = false;
        }
        SaveFile.IsEnabled = valid;
        return valid ? path : null;
    }

    private async void Browse_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (Owner == null) return;
            var folders = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = _template ? "Choose a template folder" : "Choose a folder for the drawing",
                AllowMultiple = false
            });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) Folder.Text = path;
        }
        catch (Exception exception) { Feedback.Text = exception.Message; }
    }

    private async void Save_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ValidateInput() is not { } path || _owner is null) return;
        try
        {
            var fullPath = Path.GetFullPath(path);
            if (_template)
            {
                _saving = true;
                IsEnabled = false;
                try { await _owner.SaveDrawingTemplateAsync(fullPath, Description.Text ?? "", _replacePath != null); }
                finally { _saving = false; IsEnabled = true; }
                Close();
            }
            else if (_owner.NewDrawingPathError(fullPath) is { } error) NameError.Text = error;
            else Close(fullPath);
        }
        catch (Exception exception) { Feedback.Text = exception.Message; }
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
