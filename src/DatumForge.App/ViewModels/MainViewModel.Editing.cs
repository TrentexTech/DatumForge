using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    public DrawingCommandEngine Commands { get; } = new();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInspectionReport))]
    public partial string? InspectionReport { get; set; }
    public bool HasInspectionReport => InspectionReport is not null;
    public IReadOnlyList<string> DrawingTools => DrawingCommands.DrawingTools;
    public IReadOnlyList<string> ModifyTools => DrawingCommands.ModifyTools;
    public IReadOnlyList<TextJustification> Justifications { get; } = Enum.GetValues<TextJustification>();
    public IReadOnlyList<TextVerticalAlignment> VerticalAlignments { get; } = Enum.GetValues<TextVerticalAlignment>();
    public IReadOnlyList<double> LetterHeights { get; } = [1.8, 2.5, 3.5, 5, 7, 10, 12, 14, 20, 25, 50];
    [ObservableProperty] public partial TextJustification Justification { get; set; }
    [ObservableProperty] public partial TextVerticalAlignment VerticalJustification { get; set; }
    [ObservableProperty] public partial double LetterHeight { get; set; } = TextGeometry.DefaultHeight;

    partial void OnJustificationChanged(TextJustification value)
    {
        Commands.Justification = value;
        LayoutRevision++;
    }

    partial void OnVerticalJustificationChanged(TextVerticalAlignment value)
    {
        Commands.VerticalAlignment = value;
        LayoutRevision++;
    }

    partial void OnLetterHeightChanged(double value)
    {
        Commands.LetterHeight = value;
        LayoutRevision++;
    }

    public bool CanChainDimensions => Commands.Tool is DrawingCommand.Dimension or DrawingCommand.DimHorizontal or DrawingCommand.DimVertical;
    [ObservableProperty] public partial bool ChainDimensions { get; set; }

    partial void OnChainDimensionsChanged(bool value)
    {
        Commands.ChainDimensions = value;
        LayoutRevision++;
        if (CanChainDimensions && Commands.Anchor is null)
            StatusText = value ? "Pick two points and place the first span, then pick each next point" : "Pick two points and place the dimension line";
    }

    public string ToolStatus => $"TOOL: {ActiveTool.ToUpperInvariant()}" + (Commands.UsesPickedPivot ? " AROUND POINT" : "") +
        (Commands.IsSelectingTargets ? " · SELECT OBJECTS" : "");

    public string UndoToolTip => BuildShortcutToolTip("Undo", KeyBindingDefaults.Undo);
    public string RedoToolTip => BuildShortcutToolTip("Redo", KeyBindingDefaults.Redo);
    public ArcPointOrder ArcOrder => UserSettings.Preferences.ArcOrder;
    public bool IsArcEndSecond => ArcOrder == ArcPointOrder.StartEndMid;
    public CommandTip ArcToolTip => new(BuildShortcutToolTip("Arc", KeyBindingDefaults.Arc),
        IsArcEndSecond ? "Pick the start, end and then a point on the arc." : "Pick the start, a point on the arc and then the end.");

    private void NotifyToolChanged()
    {
        OnPropertyChanged(nameof(ActiveTool));
        OnPropertyChanged(nameof(CanChainDimensions));
        OnPropertyChanged(nameof(ToolStatus));
    }

    public void RecordEntityCreated(DrawingEntity entity) => Commands.RecordEntityAdded(entity);

    public void UpdateSelection(IEnumerable<Guid> entityIds)
    {
        Commands.SetSelection(entityIds);
        SelectedEntityCount = Commands.Selection.Count;
        RefreshProperties();
        EraseCommand.NotifyCanExecuteChanged();
        StatusText = SelectedEntityCount == 0 ? "No selection" : $"{SelectedEntityCount} selected";
    }

    public void ApplyTransform(EntityTransformKind kind, IEnumerable<Guid> entityIds, CadPoint reference, CadPoint target) =>
        Commands.ApplyTransform(kind, entityIds, reference, target);

    private void OnCommandExecuted(CommandResult result)
    {
        // Switching pivot modes keeps the same tool binding.
        if (result.Effect == CommandEffect.Tool && Commands.Tool is DrawingCommand.Rotate or DrawingCommand.Scale &&
            Commands.Anchor is null)
        {
            if (DrawingCommandEngine.IsMeasurementText(CoordinateInputText, false)) CoordinateInputText = string.Empty;
            LayoutRevision++;
        }
        if (result.Report is not null || result.Effect is CommandEffect.Drawing or CommandEffect.Script or CommandEffect.Layers or CommandEffect.Properties)
            InspectionReport = result.Report;
        if (result.Effect == CommandEffect.Properties)
        {
            NotifyToolChanged();
            SelectedEntityCount = Commands.Selection.Count;
            RefreshProperties(keepVertex: true);
            NotifyDrawingChanged(result.Message);
            return;
        }
        if (result.Effect == CommandEffect.Script)
        {
            NotifyToolChanged();
            SelectedEntityCount = Commands.Selection.Count;
            if (ActiveDrawing?.Layers.Count == Layers.Count) SyncActiveLayer();
            RefreshLayoutState();
            RefreshProperties();
            NotifyDrawingChanged(result.Message);
            return;
        }
        if (result.Effect is CommandEffect.Tool or CommandEffect.Drawing or CommandEffect.Selection || !result.Success)
            NotifyToolChanged();
        if (result.Effect == CommandEffect.Drawing)
        {
            ResetSelection();
            NotifyDrawingChanged(result.Message);
            return;
        }
        if (result.Effect == CommandEffect.Layout) DrawingAidChanged();
        if (result.Effect == CommandEffect.Layers) LayersChanged();
        if (result.Effect == CommandEffect.LayerSettings)
        {
            NotifyToolChanged();
            LayersChanged();
            ResetSelection();
            InspectionReport = null;
            foreach (var item in Layers) item.NotifyState();
            LayerStyleRevision++;
            ViewportRevision++;
        }
        if (result.Effect is CommandEffect.Selection or CommandEffect.Layers or CommandEffect.Tool)
            RefreshProperties();
        if (result.Effect == CommandEffect.Selection)
        {
            SelectedEntityCount = Commands.Selection.Count;
            EraseCommand.NotifyCanExecuteChanged();
            ViewportRevision++;
        }
        StatusText = result.Message;
    }

    public ScriptResult RunScript(string script, int startLine = 1, ScriptExecutionMode mode = ScriptExecutionMode.Atomic)
    {
        var result = Commands.ExecuteScript(script, startLine, mode);
        InspectionReport = result.Report;
        StatusText = result.Message;
        return result;
    }

    internal ScriptResult? SubmitMultiline(string? input)
    {
        if (Commands.IsAwaitingText || input is null || input.AsSpan().IndexOfAny('\r', '\n') < 0) return null;
        var result = RunScript(input);
        if (result.Success) CoordinateInputText = string.Empty;
        return result;
    }

    public bool TryExecuteTextCommand(string? input)
    {
        if (SubmitMultiline(input) is not null) return true;
        if (Commands.IsAwaitingText || !DrawingCommands.TrySplit(input, out _, out _)) return false;
        if (Commands.Execute(input).Success) CoordinateInputText = string.Empty;
        return true;
    }

    [RelayCommand]
    private void ChooseArcOrder(ArcPointOrder order)
    {
        if (ArcOrder != order)
        {
            UserSettings.Preferences.ArcOrder = order;
            Commands.ArcOrder = order;
            OnPropertyChanged(nameof(ArcOrder));
            OnPropertyChanged(nameof(IsArcEndSecond));
            OnPropertyChanged(nameof(ArcToolTip));
        }
        SelectTool("Arc");
    }

    [RelayCommand]
    private void RotateAroundPoint() => Commands.BeginRotationAroundPoint();

    [RelayCommand]
    private void ScaleAroundPoint() => Commands.BeginScaleAroundPoint();

    [RelayCommand]
    private void SelectTool(string? tool)
    {
        if (tool == "Erase") Commands.Execute(DrawingCommand.Erase);
        else if (DrawingCommands.TryResolveTool(tool, out var command)) Commands.Execute(command);
    }

    [RelayCommand(CanExecute = nameof(CanErase))]
    private void Erase() => Commands.Execute(DrawingCommand.Erase);
    private bool CanErase() => Commands.CanErase;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => Commands.Execute(DrawingCommand.Undo);
    private bool CanUndo() => Commands.CanUndo;

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => Commands.Execute(DrawingCommand.Redo);
    private bool CanRedo() => Commands.CanRedo;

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
        Commands.SetSelection([]);
        PropertyEditor = null;
        SelectedEntityCount = 0;
        EraseCommand.NotifyCanExecuteChanged();
    }
}
