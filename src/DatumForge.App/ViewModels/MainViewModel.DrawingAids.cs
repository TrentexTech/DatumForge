using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    public bool HasLayout => SelectedLayout is not null;
    public bool GridVisible => SelectedLayout?.ShowGrid == true;
    public bool SnappingAidsEnabled => SelectedLayout?.SnappingAidsEnabled == true;
    public bool OrthoEnabled => SelectedLayout?.OrthographicTracking == true;
    public bool PolarEnabled => SelectedLayout?.PolarTracking == true;
    public bool GridSnapEnabled => SelectedLayout?.SnapToGrid == true;
    public bool ObjectSnapEnabled => SelectedLayout?.SnapToObjects == true;
    public string GridStatus => GridVisible ? "Grid on" : "Grid off";
    public string OrthoStatus => OrthoEnabled ? "Ortho on" : "Ortho off";
    public string PolarStatus => PolarEnabled ? "Polar on" : "Polar off";
    public string SnapStatus => GridSnapEnabled ? "Grid snap on" : "Grid snap off";
    public string ObjectSnapStatus => ObjectSnapEnabled ? "Object snap on" : "Object snap off";
    public string SnappingSummary => SnappingAidsEnabled
        ? $"Pause snapping and tracking\n{SnapStatus} · {ObjectSnapStatus}" +
          (OrthoEnabled ? " · Ortho" : PolarEnabled ? $" · Polar {PolarAngleText}" : "")
        : "Resume snapping and tracking";
    public string GridSpacingText => SelectedLayout?.GridSpacing.ToString(CultureInfo.InvariantCulture) ?? "—";
    public string PolarAngleText => SelectedLayout is { } layout
        ? FormattableString.Invariant($"{layout.PolarIncrementDegrees}°") : "—";

    public string GridToolTip => BuildShortcutToolTip("Show or hide the grid", KeyBindingDefaults.ToggleGrid);
    public string OrthoToolTip => BuildShortcutToolTip("Constrain to horizontal or vertical", KeyBindingDefaults.ToggleOrtho);
    public string PolarToolTip => BuildShortcutToolTip("Track at the selected angle increment", KeyBindingDefaults.TogglePolar);
    public string GridSnapToolTip => BuildShortcutToolTip("Snap to the grid even when hidden", KeyBindingDefaults.ToggleGridSnap);
    public string ObjectSnapToolTip => BuildShortcutToolTip("Snap to points on geometry", KeyBindingDefaults.ToggleObjectSnap);
    public bool SnapEndpointEnabled { get => HasSnapMode(ObjectSnapMode.Endpoint); set => SetSnapMode(ObjectSnapMode.Endpoint, value); }
    public bool SnapMidpointEnabled { get => HasSnapMode(ObjectSnapMode.Midpoint); set => SetSnapMode(ObjectSnapMode.Midpoint, value); }
    public bool SnapCenterEnabled { get => HasSnapMode(ObjectSnapMode.Center); set => SetSnapMode(ObjectSnapMode.Center, value); }
    public bool SnapIntersectionEnabled { get => HasSnapMode(ObjectSnapMode.Intersection); set => SetSnapMode(ObjectSnapMode.Intersection, value); }
    public bool SnapQuadrantEnabled { get => HasSnapMode(ObjectSnapMode.Quadrant); set => SetSnapMode(ObjectSnapMode.Quadrant, value); }
    public bool SnapPerpendicularEnabled { get => HasSnapMode(ObjectSnapMode.Perpendicular); set => SetSnapMode(ObjectSnapMode.Perpendicular, value); }
    public bool SnapTangentEnabled { get => HasSnapMode(ObjectSnapMode.Tangent); set => SetSnapMode(ObjectSnapMode.Tangent, value); }
    public bool SnapExtensionEnabled { get => HasSnapMode(ObjectSnapMode.Extension); set => SetSnapMode(ObjectSnapMode.Extension, value); }
    public bool SnapParallelEnabled { get => HasSnapMode(ObjectSnapMode.Parallel); set => SetSnapMode(ObjectSnapMode.Parallel, value); }
    public bool SnapNearestEnabled { get => HasSnapMode(ObjectSnapMode.Nearest); set => SetSnapMode(ObjectSnapMode.Nearest, value); }

    [RelayCommand]
    private void ToggleGrid()
    {
        if (SelectedLayout is null) return;
        SelectedLayout.ShowGrid = !SelectedLayout.ShowGrid;
        DrawingAidChanged();
    }

    public bool TrySetGridSpacing(double spacing)
    {
        if (SelectedLayout is not { } layout || !double.IsFinite(spacing) || spacing <= 0) return false;
        if (layout.GridSpacing == spacing) return true;
        layout.GridSpacing = spacing;
        DrawingAidChanged();
        StatusText = $"Grid spacing set to {GridSpacingText} {UnitSymbol}";
        return true;
    }

    public bool TrySetPolarIncrement(double degrees)
    {
        if (SelectedLayout is not { } layout || !double.IsFinite(degrees) || degrees is <= 0 or > 180) return false;
        if (layout.PolarIncrementDegrees == degrees) return true;
        layout.PolarIncrementDegrees = degrees;
        DrawingAidChanged();
        StatusText = $"Polar increment set to {PolarAngleText}";
        return true;
    }

    [RelayCommand]
    private void ToggleSnappingAids()
    {
        if (SelectedLayout is null) return;
        SelectedLayout.SnappingAidsEnabled = !SelectedLayout.SnappingAidsEnabled;
        DrawingAidChanged();
    }

    [RelayCommand]
    private void ToggleOrtho()
    {
        if (SelectedLayout is null) return;
        SelectedLayout.OrthographicTracking = !SelectedLayout.OrthographicTracking;
        if (SelectedLayout.OrthographicTracking) SelectedLayout.PolarTracking = false;
        DrawingAidChanged();
    }

    [RelayCommand]
    private void TogglePolar()
    {
        if (SelectedLayout is null) return;
        SelectedLayout.PolarTracking = !SelectedLayout.PolarTracking;
        if (SelectedLayout.PolarTracking) SelectedLayout.OrthographicTracking = false;
        DrawingAidChanged();
    }

    [RelayCommand]
    private void ToggleSnap()
    {
        if (SelectedLayout is null) return;
        SelectedLayout.SnapToGrid = !SelectedLayout.SnapToGrid;
        DrawingAidChanged();
    }

    [RelayCommand]
    private void ToggleObjectSnap()
    {
        if (SelectedLayout is null) return;
        SelectedLayout.SnapToObjects = !SelectedLayout.SnapToObjects;
        DrawingAidChanged();
    }

    private void DrawingAidChanged()
    {
        MarkActiveWorkDirty();
        RefreshLayoutState();
    }

    private void RefreshLayoutState()
    {
        LayoutRevision++;
        OnPropertyChanged(nameof(HasLayout));
        OnPropertyChanged(nameof(GridVisible));
        OnPropertyChanged(nameof(SnappingAidsEnabled));
        OnPropertyChanged(nameof(OrthoEnabled));
        OnPropertyChanged(nameof(PolarEnabled));
        OnPropertyChanged(nameof(GridSnapEnabled));
        OnPropertyChanged(nameof(ObjectSnapEnabled));
        OnPropertyChanged(nameof(GridSpacingText));
        OnPropertyChanged(nameof(PolarAngleText));
        OnPropertyChanged(nameof(GridStatus));
        OnPropertyChanged(nameof(OrthoStatus));
        OnPropertyChanged(nameof(PolarStatus));
        OnPropertyChanged(nameof(SnapStatus));
        OnPropertyChanged(nameof(ObjectSnapStatus));
        OnPropertyChanged(nameof(SnappingSummary));
        OnPropertyChanged(nameof(SnapEndpointEnabled));
        OnPropertyChanged(nameof(SnapMidpointEnabled));
        OnPropertyChanged(nameof(SnapCenterEnabled));
        OnPropertyChanged(nameof(SnapIntersectionEnabled));
        OnPropertyChanged(nameof(SnapQuadrantEnabled));
        OnPropertyChanged(nameof(SnapPerpendicularEnabled));
        OnPropertyChanged(nameof(SnapTangentEnabled));
        OnPropertyChanged(nameof(SnapExtensionEnabled));
        OnPropertyChanged(nameof(SnapParallelEnabled));
        OnPropertyChanged(nameof(SnapNearestEnabled));
        OnPropertyChanged(nameof(ZoomStatus));
        OnPropertyChanged(nameof(SelectedLayout));
    }

    private bool HasSnapMode(ObjectSnapMode mode) => SelectedLayout?.ObjectSnaps.HasFlag(mode) == true;

    private void SetSnapMode(ObjectSnapMode mode, bool enabled)
    {
        if (SelectedLayout is null || HasSnapMode(mode) == enabled) return;
        if (enabled) SelectedLayout.ObjectSnaps |= mode;
        else SelectedLayout.ObjectSnaps &= ~mode;
        DrawingAidChanged();
    }
}
