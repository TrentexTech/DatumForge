using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    private readonly DrawingEditJournal _editJournal = new();
    private readonly HashSet<Guid> _selectedEntityIds = [];

    public IReadOnlyList<string> DrawingTools { get; } = ["Select", "Line", "Polyline", "Circle", "Arc", "Rectangle", "Text", "Dimension"];
    public IReadOnlyList<string> ModifyTools { get; } = ["Move", "Copy", "Rotate", "Scale", "Mirror"];

    public string ToolStatus => $"TOOL: {ActiveTool.ToUpperInvariant()}";

    public string UndoToolTip => BuildShortcutToolTip("Undo", KeyBindingDefaults.Undo);
    public string RedoToolTip => BuildShortcutToolTip("Redo", KeyBindingDefaults.Redo);
    public string EraseToolTip => BuildShortcutToolTip("Erase selected entities", KeyBindingDefaults.Erase);
    public ArcPointOrder ArcOrder => UserSettings.Preferences.ArcOrder;
    public bool IsArcEndSecond => ArcOrder == ArcPointOrder.StartEndMid;
    private string ArcPrompt => IsArcEndSecond ? "Arc · Start → End → Mid" : "Arc · Start → Mid → End";
    public string ArcToolTip => BuildShortcutToolTip(ArcPrompt, KeyBindingDefaults.Arc);

    partial void OnActiveToolChanged(string value) => OnPropertyChanged(nameof(ToolStatus));

    public void RecordEntityCreated(DrawingEntity entity)
    {
        if (ActiveDrawing is null) return;
        _editJournal.RecordEntityAdded(ActiveDrawing, entity);
        NotifyDrawingChanged($"Created {entity.Kind}");
    }

    public void UpdateSelection(IEnumerable<Guid> entityIds)
    {
        _selectedEntityIds.Clear();
        _selectedEntityIds.UnionWith(entityIds);
        SelectedEntityCount = _selectedEntityIds.Count;
        EraseCommand.NotifyCanExecuteChanged();
        StatusText = SelectedEntityCount == 0 ? "No selection" : $"{SelectedEntityCount} selected";
    }

    public void ApplyTransform(EntityTransformKind kind, IEnumerable<Guid> entityIds, CadPoint reference, CadPoint target)
    {
        if (ActiveDrawing is null) return;
        var count = kind switch
        {
            EntityTransformKind.Move => _editJournal.Move(ActiveDrawing, entityIds, reference, target),
            EntityTransformKind.Copy => _editJournal.Copy(ActiveDrawing, entityIds, reference, target),
            EntityTransformKind.Rotate => _editJournal.Rotate(ActiveDrawing, entityIds, reference, target),
            EntityTransformKind.Scale => _editJournal.Scale(ActiveDrawing, entityIds, reference, target),
            EntityTransformKind.Mirror => _editJournal.Mirror(ActiveDrawing, entityIds, reference, target),
            _ => 0
        };
        if (count == 0)
        {
            StatusText = "Transform needs editable entities and two distinct reference points";
            return;
        }

        ActiveTool = "Select";
        ResetSelection();
        NotifyDrawingChanged($"{PastTense(kind)} {count} {(count == 1 ? "entity" : "entities")}");
    }

    public void ReportCoordinateSubmission(bool success, bool completed, string message)
    {
        if (success) CoordinateInputText = string.Empty;
        if (!completed) StatusText = message;
    }

    public bool TryExecuteTextCommand(string? input)
    {
        var command = input?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(command)) return false;
        var tool = command switch
        {
            "select" or "sel" => "Select",
            "line" or "l" => "Line",
            "polyline" or "pl" => "Polyline",
            "circle" or "c" => "Circle",
            "arc" or "a" => "Arc",
            "rectangle" or "rect" or "rec" => "Rectangle",
            "text" or "t" => "Text",
            "dimension" or "dim" => "Dimension",
            "move" or "m" => "Move",
            "copy" or "co" => "Copy",
            "rotate" or "ro" => "Rotate",
            "scale" or "sc" => "Scale",
            "mirror" or "mi" => "Mirror",
            _ => null
        };
        if (tool is not null)
        {
            SelectTool(tool);
            CoordinateInputText = string.Empty;
            return true;
        }

        switch (command)
        {
            case "undo" or "u":
                if (UndoCommand.CanExecute(null)) UndoCommand.Execute(null);
                else StatusText = "Nothing to undo";
                break;
            case "redo":
                if (RedoCommand.CanExecute(null)) RedoCommand.Execute(null);
                else StatusText = "Nothing to redo";
                break;
            case "erase" or "delete" or "e":
                if (EraseCommand.CanExecute(null)) EraseCommand.Execute(null);
                else StatusText = "Select editable entities before erasing";
                break;
            case "grid":
                ToggleGrid();
                StatusText = GridStatus;
                break;
            case "snap":
                ToggleSnap();
                StatusText = SnapStatus;
                break;
            case "ortho":
                ToggleOrtho();
                StatusText = OrthoStatus;
                break;
            case "polar":
                TogglePolar();
                StatusText = PolarStatus;
                break;
            case "osnap":
                ToggleObjectSnap();
                StatusText = ObjectSnapStatus;
                break;
            default:
                return false;
        }

        CoordinateInputText = string.Empty;
        return true;
    }

    [RelayCommand]
    private void ChooseArcOrder(ArcPointOrder order)
    {
        if (ArcOrder != order)
        {
            UserSettings.Preferences.ArcOrder = order;
            OnPropertyChanged(nameof(ArcOrder));
            OnPropertyChanged(nameof(IsArcEndSecond));
            OnPropertyChanged(nameof(ArcToolTip));
        }
        SelectTool("Arc");
    }

    [RelayCommand]
    private void SelectTool(string? tool)
    {
        if (string.IsNullOrWhiteSpace(tool)) return;
        if (Enum.TryParse<EntityTransformKind>(tool, out _) && _selectedEntityIds.Count == 0)
        {
            ActiveTool = "Select";
            StatusText = $"Select one or more editable entities before choosing {tool}";
            return;
        }

        ActiveTool = tool;
        StatusText = ActiveTool switch
        {
            "Select" => "Select entities",
            "Move" or "Copy" => $"{ActiveTool}: choose a base point, then a target point",
            "Rotate" => "Rotate: choose a reference point, then type degrees or pick a target",
            "Scale" => "Scale: choose reference and target points around the selection center",
            "Mirror" => "Mirror: choose two distinct points on the reflection axis",
            "Rectangle" => "Rectangle: pick the first corner, then type width and press Tab for height",
            "Arc" => ArcPrompt,
            "Dimension" => "Dimension: choose two points to measure their aligned distance",
            "Text" => "Text: choose an insertion point, then enter content in the command bar",
            _ => $"{ActiveTool}: click in the viewport to draw"
        };
    }

    [RelayCommand(CanExecute = nameof(CanErase))]
    private void Erase()
    {
        if (ActiveDrawing is null) return;
        var requestedCount = _selectedEntityIds.Count;
        var erasedCount = _editJournal.Erase(ActiveDrawing, _selectedEntityIds);
        ResetSelection();
        if (erasedCount == 0 && requestedCount > 0)
        {
            StatusText = "Selection is on a locked layer";
            return;
        }
        NotifyDrawingChanged($"Erased {erasedCount} {(erasedCount == 1 ? "entity" : "entities")}");
    }

    private bool CanErase() => ActiveDrawing is not null && _selectedEntityIds.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (ActiveDrawing is null) return;
        var description = _editJournal.Undo(ActiveDrawing);
        if (description is null) return;
        ResetSelection();
        NotifyDrawingChanged($"Undid: {description}");
    }

    private bool CanUndo() => ActiveDrawing is not null && _editJournal.CanUndo(ActiveDrawing.Id);

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (ActiveDrawing is null) return;
        var description = _editJournal.Redo(ActiveDrawing);
        if (description is null) return;
        ResetSelection();
        NotifyDrawingChanged($"Redid: {description}");
    }

    private bool CanRedo() => ActiveDrawing is not null && _editJournal.CanRedo(ActiveDrawing);

    private void NotifyDrawingChanged(string status)
    {
        if (ActiveDrawing is { } drawing && drawing.Layers.Count != Layers.Count) RefreshLayers(drawing);
        MarkActiveWorkDirty();
        ViewportRevision++;
        EntityCount = ActiveDrawing?.Entities.Count ?? 0;
        OnPropertyChanged(nameof(SelectedDrawingTab));
        OnPropertyChanged(nameof(ActiveDrawing));
        StatusText = $"{status} · {ActiveDrawing?.Entities.Count ?? 0} entities · unsaved";
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        EraseCommand.NotifyCanExecuteChanged();
    }

    private void ResetSelection()
    {
        _selectedEntityIds.Clear();
        SelectedEntityCount = 0;
        EraseCommand.NotifyCanExecuteChanged();
    }

    private static string PastTense(EntityTransformKind kind) => kind switch
    {
        EntityTransformKind.Move => "Moved",
        EntityTransformKind.Copy => "Copied",
        EntityTransformKind.Rotate => "Rotated",
        EntityTransformKind.Scale => "Scaled",
        EntityTransformKind.Mirror => "Mirrored",
        _ => "Transformed"
    };
}
