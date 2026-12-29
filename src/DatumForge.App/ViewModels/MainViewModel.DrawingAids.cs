using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    public bool HasLayout => SelectedLayout is not null;
    public double GridOpacityPercent
    {
        get => Math.Round((SelectedLayout?.GridOpacity ?? .2) * 100);
        set
        {
            if (SelectedLayout is not { } layout || !double.IsFinite(value)) return;
            var opacity = Math.Clamp(Math.Round(value), 0, 100) / 100;
            if (layout.GridOpacity == opacity) return;
            layout.GridOpacity = opacity;
            DisplayChanged();
        }
    }

    public bool ShowMinorGrid
    {
        get => SelectedLayout?.ShowMinorGrid == true;
        set
        {
            if (SelectedLayout is not { } layout || layout.ShowMinorGrid == value) return;
            layout.ShowMinorGrid = value;
            DisplayChanged();
        }
    }

    public bool ScreenWeights => SelectedLayout is { ShowLineWeights: true, ScaleLineWeights: false };
    public bool ScaledWeights => SelectedLayout is { ShowLineWeights: true, ScaleLineWeights: true };
    public bool Hairlines => SelectedLayout is { ShowLineWeights: false };

    [RelayCommand]
    private void SetLineWeights(string mode)
    {
        if (SelectedLayout is not { } layout || mode is not ("Screen" or "Scaled" or "Hairline")) return;
        var show = mode != "Hairline";
        var scale = mode == "Scaled";
        if (layout.ShowLineWeights == show && layout.ScaleLineWeights == scale) return;
        (layout.ShowLineWeights, layout.ScaleLineWeights) = (show, scale);
        DisplayChanged();
        StatusText = $"Line weights · {mode}";
    }

    private void DisplayChanged()
    {
        // Standalone layouts are temporary, so a display change alone doesn't need Save As.
        if (HasProject && SelectedDrawingTab?.IsStandalone == false) MarkActiveWorkDirty();
        RefreshLayoutState();
    }

    public bool GridVisible => SelectedLayout?.ShowGrid == true;
    public bool SnappingAidsEnabled => SelectedLayout?.SnappingAidsEnabled == true;
    public bool OrthoEnabled => SelectedLayout?.OrthographicTracking == true;
    public int OrthoPlaneIndex
    {
        get => (int)(SelectedLayout?.TrackingPlane ?? OrthoPlane.Standard);
        set
        {
            if (SelectedLayout is not { } layout || !Enum.IsDefined((OrthoPlane)value) || value == (int)layout.TrackingPlane) return;
            layout.TrackingPlane = (OrthoPlane)value;
            layout.OrthographicTracking = true;
            layout.PolarTracking = false;
            DrawingAidChanged();
        }
    }
    public bool PolarEnabled => SelectedLayout?.PolarTracking == true;
    public bool GridSnapEnabled => SelectedLayout?.SnapToGrid == true;
    public bool ObjectSnapEnabled => SelectedLayout?.SnapToObjects == true;
    public string GridStatus => GridVisible ? "Grid on" : "Grid off";
    public string OrthoStatus => OrthoEnabled ? "Ortho on" : "Ortho off";
    public string PolarStatus => PolarEnabled ? "Polar on" : "Polar off";
    public string SnapStatus => GridSnapEnabled ? "Grid snap on" : "Grid snap off";
    public string ObjectSnapStatus => ObjectSnapEnabled ? "Object snap on" : "Object snap off";
    public CommandTip SnappingSummary => new(SnappingAidsEnabled ? "Pause snapping aids" : "Resume snapping aids",
        $"{SnapStatus} · {ObjectSnapStatus}" + (OrthoEnabled ? " · Ortho" : PolarEnabled ? $" · Polar {PolarAngleText}" : ""));
    public string GridSpacingText => SelectedLayout?.GridSpacing.ToString(CultureInfo.InvariantCulture) ?? "—";
    public string PolarAngleText => SelectedLayout is { } layout
        ? FormattableString.Invariant($"{layout.PolarIncrementDegrees}°") : "—";

    public string GridToolTip => BuildShortcutToolTip(GridVisible ? "Hide grid" : "Show grid", KeyBindingDefaults.ToggleGrid);
    public CommandTip OrthoToolTip => new(BuildShortcutToolTip("Ortho", KeyBindingDefaults.ToggleOrtho),
        OrthoPlaneIndex == 0 ? "Constrain movement to horizontal or vertical." : $"Track along the {SelectedLayout?.TrackingPlane} isometric axes.");
    public CommandTip PolarToolTip => new(BuildShortcutToolTip("Polar", KeyBindingDefaults.TogglePolar),
        "Track at the selected angle increment.");
    public CommandTip GridSnapToolTip => new(BuildShortcutToolTip("Grid snap", KeyBindingDefaults.ToggleGridSnap),
        "Snap to grid points even when the grid is hidden.");
    public CommandTip ObjectSnapToolTip => new(BuildShortcutToolTip("Object snap", KeyBindingDefaults.ToggleObjectSnap),
        "Snap to points on geometry using the selected modes.");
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
    private void ToggleGrid() => Commands.Execute(DrawingCommand.Grid);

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
    private void ToggleOrtho() => Commands.Execute(DrawingCommand.Ortho);

    [RelayCommand]
    private void TogglePolar() => Commands.Execute(DrawingCommand.Polar);

    [RelayCommand]
    private void ToggleSnap() => Commands.Execute(DrawingCommand.Snap);

    [RelayCommand]
    private void ToggleObjectSnap() => Commands.Execute(DrawingCommand.Osnap);

    private void DrawingAidChanged()
    {
        MarkActiveWorkDirty();
        RefreshLayoutState();
    }

    private void RefreshLayoutState()
    {
        LayoutRevision++;
        OnPropertyChanged(nameof(HasLayout));
        OnPropertyChanged(nameof(ScreenWeights));
        OnPropertyChanged(nameof(ScaledWeights));
        OnPropertyChanged(nameof(Hairlines));
        OnPropertyChanged(nameof(GridVisible));
        OnPropertyChanged(nameof(GridOpacityPercent));
        OnPropertyChanged(nameof(ShowMinorGrid));
        OnPropertyChanged(nameof(GridToolTip));
        OnPropertyChanged(nameof(SnappingAidsEnabled));
        OnPropertyChanged(nameof(OrthoEnabled));
        OnPropertyChanged(nameof(OrthoPlaneIndex));
        OnPropertyChanged(nameof(OrthoToolTip));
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
        NotifyViewState();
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
