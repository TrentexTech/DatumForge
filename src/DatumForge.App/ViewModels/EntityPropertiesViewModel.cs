using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty] public partial EntityPropertiesViewModel? PropertyEditor { get; private set; }

    private void RefreshProperties(bool keepVertex = false)
    {
        var vertex = keepVertex ? PropertyEditor?.Vertex ?? 1 : 1;
        PropertyEditor = null;
        if (ActiveDrawing is not { } drawing || Commands.Selection.Count == 0 ||
            !ViewportModules.Any(m => m.IsProperties)) return;
        var selected = drawing.Entities.Where(e => Commands.Selection.Contains(e.Id)).ToArray();
        if (selected.Length != 0) PropertyEditor = new(this, drawing, selected, vertex);
    }
}

public sealed partial class EntityPropertiesViewModel : ViewModelBase
{
    private readonly MainViewModel _owner;
    private readonly DrawingEntity[] _selected;
    private readonly string? _originalLayer;
    private PropertyInput? _active;
    private PropertyInput? _alignment;
    private bool _refreshing;

    public string Title { get; }
    public string Subtitle { get; }
    public DrawingView? View { get; }
    public string? ViewSummary { get; }
    public bool HasView => View != null;

    [RelayCommand]
    private void SelectView()
    {
        if (View != null) _owner.Commands.SelectView(View.Id);
    }
    public string[] LayerNames { get; }
    public bool Editable { get; }
    public int VertexCount { get; }
    public bool HasVertices => VertexCount > 0;
    public bool HasAlignment => _alignment is not null;
    public static IReadOnlyList<string> AlignmentOptions { get; } =
        (from row in Enum.GetValues<TextVerticalAlignment>().Reverse()
         from column in Enum.GetValues<TextJustification>()
         select $"{row} {column}").ToArray();
    public string? Alignment
    {
        get => _alignment?.Value is { Length: > 0 } value ? value : null;
        set
        {
            if (_alignment is null || value is null || value == Alignment) return;
            _alignment.Value = value;
            OnPropertyChanged();
        }
    }
    [ObservableProperty] public partial int Vertex { get; private set; }
    [ObservableProperty] public partial string? Layer { get; set; }
    [ObservableProperty] public partial string StyleSummary { get; private set; }
    [ObservableProperty] public partial string LayerColor { get; private set; } = "Transparent";
    [ObservableProperty] public partial PropertyInput[] Fields { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DrawingEntity> Preview { get; private set; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasError), nameof(LayerError))]
    public partial string? Error { get; private set; }
    public bool HasError => Error is not null;
    public string? LayerError => _active is null ? Error : null;
    [ObservableProperty] public partial bool Pending { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<PropertyMeasurement> Measurements { get; private set; } = [];

    partial void OnErrorChanged(string? value)
    {
        if (_active is not null) _active.Error = value;
    }

    internal EntityPropertiesViewModel(MainViewModel owner, DrawingDocument drawing, DrawingEntity[] selected, int vertex)
    {
        _owner = owner;
        _selected = selected;
        if (selected[0].View is { } view && selected.All(e => e.View?.Id == view.Id))
        {
            View = view;
            ViewSummary = $"{view.Name} · {view.MemberIds.Length} objects · {view.DisplayScale} · {view.RotationDegrees:G6}°";
        }
        Title = selected.Length != 1 ? $"{selected.Length} selected" : selected[0].Kind == EntityKind.Dimension
            ? $"{DimensionGeometry.Mode(selected[0])} dimension" : selected[0].Kind.ToString();
        Subtitle = selected.Length == 1 ? $"#{drawing.Entities.IndexOf(selected[0]) + 1:000}   ·   {owner.UnitSymbol}"
            : $"{(selected.All(e => e.Kind == selected[0].Kind) ? selected[0].Kind.ToString() : "Mixed types")}   ·   {owner.UnitSymbol}";
        if (selected is [{ Kind: EntityKind.Dimension or EntityKind.Leader } dimension])
            Subtitle += dimension.Attachment == null ? "   ·   Unlinked" : "   ·   Linked";
        VertexCount = selected.Min(EntityProperties.VertexCount);
        Vertex = Math.Clamp(vertex, 1, Math.Max(1, VertexCount));
        var editable = drawing.Layers.Where(l => l.IsVisible && !l.IsLocked).ToDictionary(l => l.Id);
        Editable = selected.All(e => editable.ContainsKey(e.LayerId));
        LayerNames = editable.Values.Select(l => l.Name).ToArray();
        var layer = selected.All(e => e.LayerId == selected[0].LayerId)
            ? drawing.Layers.Find(l => l.Id == selected[0].LayerId) : null;
        _originalLayer = layer?.Name;
        StyleSummary = Style(layer);
        LayerColor = layer?.Color ?? "Transparent";
        Layer = _originalLayer;
        LoadFields();
    }

    private static string Style(DrawingLayer? layer) => layer is null ? "By layer · Mixed" :
        FormattableString.Invariant($"By layer · {layer.Color} · {layer.LineType} · {layer.LineWeightMm} mm");

    private void LoadFields()
    {
        var properties = EntityProperties.Common(_selected, Vertex);
        if (properties.FirstOrDefault(p => p.Key == "ALIGNMENT") is { } anchor)
            _alignment = new PropertyInput(this, anchor);
        Fields = properties.Where(f => f.Key != "ALIGNMENT").Select(f => new PropertyInput(this, f)).ToArray();
        UpdateMeasurements(_selected);
    }

    private void UpdateMeasurements(IReadOnlyList<DrawingEntity> entities)
    {
        Measurements = entities.Count != 1 ? [] : EntityProperties.Measurements(entities[0]).Select(m =>
            new PropertyMeasurement(m.Label, FormattableString.Invariant($"{m.Value:G8} {_owner.UnitSymbol}{(m.IsArea ? "²" : "")}"))).ToArray();
    }

    [RelayCommand]
    private void PreviousVertex() => ChangeVertex(Vertex - 1);
    [RelayCommand]
    private void NextVertex() => ChangeVertex(Vertex + 1);

    private void ChangeVertex(int vertex)
    {
        if (vertex < 1 || vertex > VertexCount) return;
        Cancel();
        Vertex = vertex;
        LoadFields();
    }

    partial void OnLayerChanged(string? value)
    {
        if (value is not null) Edit(null, value);
    }

    internal void Edit(PropertyInput? field, string input)
    {
        if (_refreshing || _owner.PropertyEditor != this || !Editable) return;
        Error = null;
        _active = field;
        Pending = input != (field is null ? _originalLayer : field.Property.Value ?? "");
        Preview = [];
        if (Pending)
        {
            var result = _owner.Commands.PreviewProperty(field?.Property.Key ?? "LAYER", input, out var preview);
            if (!result.Success) Error = result.Message;
            else Preview = preview;
        }
        RefreshValues();
    }

    private void RefreshValues()
    {
        _refreshing = true;
        try
        {
            if (_active is not null || !Pending) Layer = _originalLayer;
            var layer = _owner.ActiveDrawing?.Layers.Find(l => l.Name == Layer);
            StyleSummary = Style(layer);
            LayerColor = layer?.Color ?? "Transparent";
            var values = Preview.Count == 0 ? _selected : Preview;
            var properties = EntityProperties.Common(values, Vertex);
            if (_alignment is not null && _alignment != _active)
            {
                _alignment.Value = _alignment.Property.Value ?? "";
                OnPropertyChanged(nameof(Alignment));
            }
            foreach (var field in Fields)
                if (field != _active)
                    field.Value = properties.FirstOrDefault(p => p.Key == field.Property.Key)?.Value ?? "";
            UpdateMeasurements(values);
        }
        finally { _refreshing = false; }
    }

    [RelayCommand]
    public void Apply()
    {
        if (!Pending || _owner.PropertyEditor != this) return;
        var result = _owner.Commands.SetProperty(_active?.Property.Key ?? "LAYER", _active?.Value ?? Layer ?? "");
        if (!result.Success) Error = result.Message;
        else if (_owner.PropertyEditor == this) Cancel();
    }

    [RelayCommand]
    public void Cancel()
    {
        Pending = false;
        Error = null;
        Preview = [];
        _active = null;
        RefreshValues();
    }
}

public sealed record PropertyMeasurement(string Label, string Value);

public sealed partial class PropertyInput(EntityPropertiesViewModel editor, EntityProperty property) : ViewModelBase
{
    public string[] Choices { get; } = property.Key switch
    {
        "PATTERN" => Enum.GetNames<HatchPattern>(),
        "ASSOCIATIVE" or "REFERENCE" => ["On", "Off"],
        _ => []
    };
    public bool HasChoices => Choices.Length != 0;
    public string? Choice
    {
        get => HasChoices && Value.Length > 0 ? Value : null;
        set
        {
            if (value is not null && HasChoices) Value = value;
        }
    }
    public EntityProperty Property => property;
    public string? Placeholder => property.Value is null ? "Mixed" : null;
    [ObservableProperty] public partial string? Error { get; internal set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Choice))] public partial string Value { get; set; } = property.Value ?? "";
    partial void OnValueChanged(string value) => editor.Edit(this, value ?? "");
}
