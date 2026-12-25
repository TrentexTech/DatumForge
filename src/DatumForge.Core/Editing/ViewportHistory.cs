using System.Runtime.CompilerServices;
using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>Session-only view changes. Geometry edits have a separate journal.</summary>
public sealed class ViewportHistory
{
    // Viewer controls are recreated when modules move. The history lives as long
    // as its layout and never enters a portable drawing or settings file.
    private static readonly ConditionalWeakTable<LayoutDefinition, ViewportHistory> Histories = new();
    public static ViewportHistory For(LayoutDefinition layout) => Histories.GetOrCreateValue(layout);
    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;

    private const int Capacity = 64;
    private readonly List<(double Zoom, CadPoint Pan)> _back = [];
    private readonly List<(double Zoom, CadPoint Pan)> _forward = [];
    private long? _lastWheel;

    public void Record((double Zoom, CadPoint Pan) before, long? wheelMilliseconds = null)
    {
        // One run of wheel detents should take one Back operation to reverse.
        if (wheelMilliseconds is not { } now || _lastWheel is not { } last || now - last is < 0 or > 350)
        {
            if (_back.Count == Capacity) _back.RemoveAt(0);
            _back.Add(before);
        }
        _lastWheel = wheelMilliseconds;
        _forward.Clear();
    }

    public (double Zoom, CadPoint Pan)? Step((double Zoom, CadPoint Pan) current, bool forward)
    {
        _lastWheel = null;
        var from = forward ? _forward : _back;
        var to = forward ? _back : _forward;
        if (from.Count == 0) return null;
        to.Add(current);
        var next = from[^1];
        from.RemoveAt(from.Count - 1);
        return next;
    }
}
