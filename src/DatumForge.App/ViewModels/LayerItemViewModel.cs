using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Models;

namespace DatumForge.App.ViewModels;

public class LayerItemViewModel : ViewModelBase
{
    private readonly Action? _onChanged;
    internal Action<DrawingLayer>? RecordChange { get; init; }
    private bool _isActive;

    public LayerItemViewModel(DrawingLayer layer, Action? onChanged = null, Action<LayerItemViewModel>? activate = null)
    {
        Layer = layer;
        _onChanged = onChanged;
        ActivateCommand = new RelayCommand(() => activate?.Invoke(this), () => IsEditable);
    }

    public DrawingLayer Layer { get; }
    public IRelayCommand ActivateCommand { get; }
    public bool IsActive
    {
        get => _isActive;
        internal set => SetProperty(ref _isActive, value);
    }

    public string Name => Layer.Name;
    public bool IsEditable => IsVisible && !IsLocked;
    public string? EditRestriction => !IsVisible ? "Hidden" : IsLocked ? "Locked" : null;
    public string Color => Layer.Color;
    public string LineType => Layer.LineType.ToString();
    public string LineWeight => $"{Layer.LineWeightMm:0.00####} mm";
    public string StyleSummary => $"{LineType} · {LineWeight}";
    public string VisibilityAction => IsVisible ? $"Hide {Name}" : $"Show {Name}";
    public string LockAction => IsLocked ? $"Unlock {Name}" : $"Lock {Name}";
    public string? DeleteRestriction => IsLocked ? "Unlock this layer before deleting it." : null;
    public object DeleteToolTip => DeleteRestriction is { } reason ? new CommandTip($"Delete {Name}", reason) : $"Delete {Name}";
    public string Opacity => $"{Layer.Opacity:P0}";

    internal void UpdateProperties(string name, string color, CadLineType lineType, double weight)
    {
        var before = Layer.Clone();
        Layer.Name = name;
        Layer.Color = color;
        Layer.LineType = lineType;
        Layer.LineWeightMm = weight;
        RecordChange?.Invoke(before);
        NotifyStyle();
    }

    private void NotifyStyle()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(DeleteToolTip));
        OnPropertyChanged(nameof(VisibilityAction));
        OnPropertyChanged(nameof(LockAction));
        OnPropertyChanged(nameof(Color));
        OnPropertyChanged(nameof(LineType));
        OnPropertyChanged(nameof(LineWeight));
        OnPropertyChanged(nameof(StyleSummary));
    }

    public bool IsVisible
    {
        get => Layer.IsVisible;
        set
        {
            if (value == IsVisible) return;
            var before = Layer.Clone();
            Layer.IsVisible = value;
            RecordChange?.Invoke(before);
            NotifyState();
            _onChanged?.Invoke();
        }
    }

    public bool IsLocked
    {
        get => Layer.IsLocked;
        set
        {
            if (value == IsLocked) return;
            var before = Layer.Clone();
            Layer.IsLocked = value;
            RecordChange?.Invoke(before);
            NotifyState();
            _onChanged?.Invoke();
        }
    }

    internal void NotifyState()
    {
        NotifyStyle();
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(EditRestriction));
        OnPropertyChanged(nameof(DeleteRestriction));
        ActivateCommand.NotifyCanExecuteChanged();
    }
}
