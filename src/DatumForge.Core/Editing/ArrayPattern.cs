using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public enum ArrayMode { Linear, Rectangular, Circular }

/// <summary>Counts include the original selection. A rectangular array uses Count columns.</summary>
public sealed record ArrayPattern(ArrayMode Mode, int Count, int Rows = 1, double SweepDegrees = 360)
{
    public long Positions => Mode == ArrayMode.Rectangular ? (long)Count * Rows : Count;

    public string? Problem(int sourceCount)
    {
        if (!Enum.IsDefined(Mode)) return "Choose a linear, rectangular or circular pattern.";
        if (Mode == ArrayMode.Rectangular)
        {
            if (Count < 1 || Rows < 1 || Positions < 2)
                return "Enter positive whole numbers for columns and rows with at least two positions.";
        }
        else if (Count < 2) return "Enter a whole number of at least two items.";
        if (Mode == ArrayMode.Circular && (!double.IsFinite(SweepDegrees) || SweepDegrees == 0 || Math.Abs(SweepDegrees) > 360))
            return "Enter a nonzero sweep between −360° and 360°.";
        if (Positions - 1 > 10_000 / Math.Max(1, sourceCount))
            return "Reduce the count or selection to create at most 10,000 new objects.";
        return null;
    }

    internal DrawingEntity[] Copies(DrawingEntity[] sources, CadPoint stepOrCenter, out string? error)
    {
        error = Problem(sources.Length);
        if (error is not null) return [];
        if (sources.Length == 0)
        {
            error = "Select editable geometry first.";
            return [];
        }
        if (sources.Sum(e => (long)e.Points.Count) * (Positions - 1) > 1_000_000)
        {
            error = "Reduce the array to at most one million new vertices.";
            return [];
        }

        var (dx, dy) = stepOrCenter;
        if (Mode == ArrayMode.Linear && Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9)
            error = "Choose a nonzero spacing.";
        if (Mode == ArrayMode.Rectangular && (Count > 1 && Math.Abs(dx) < 1e-9 || Rows > 1 && Math.Abs(dy) < 1e-9))
            error = "Use nonzero spacing along each repeated axis.";
        if (error is not null) return [];

        var copies = new DrawingEntity[(Positions - 1) * sources.Length];
        // Full turns omit the coincident final position. Partial arcs include both ends.
        var angleStep = Mode == ArrayMode.Circular
            ? SweepDegrees / (Math.Abs(SweepDegrees) == 360 ? Count : Count - 1) * Math.PI / 180 : 0;
        for (var i = 1; i < Positions; i++)
        {
            // Derive every placement from the originals to avoid accumulating rounding errors.
            var group = Mode switch
            {
                ArrayMode.Linear => DrawingEditJournal.TranslatedCopies(sources, default, new(i * dx, i * dy)),
                ArrayMode.Rectangular => DrawingEditJournal.TranslatedCopies(sources, default, new(i % Count * dx, i / Count * dy)),
                ArrayMode.Circular => DrawingEditJournal.RotatedCopies(sources, stepOrCenter, i * angleStep),
                _ => throw new ArgumentOutOfRangeException(nameof(Mode))
            };
            if (group.Length == 0 || group.Any(e => EntityInspection.Problem(e) is not null))
            {
                error = "Array would produce invalid geometry. Check the spacing, center or sweep.";
                return [];
            }
            group.CopyTo(copies, (i - 1) * sources.Length);
        }
        return copies;
    }
}
