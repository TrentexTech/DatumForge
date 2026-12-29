using System.Collections.Immutable;

namespace DatumForge.Core.Models;

public enum HatchPattern { Parallel, Crosshatch, Steel, Brass, Solid }

// Points[0] is the pattern origin. The remaining points are consecutive snapshots
// of the loops, so normal transforms and detached copies need no source geometry.
public readonly record struct HatchLoop(Guid SourceId, int Count, bool Circle);
public sealed record HatchDefinition(HatchPattern Pattern, double Spacing, double Angle,
    bool Associative, ImmutableArray<HatchLoop> Loops);
