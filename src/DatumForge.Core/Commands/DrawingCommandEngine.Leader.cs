using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private CadPoint? _leaderLanding;
    public CadPoint? TextInsertion => Tool == DrawingCommand.Text ? Anchor : _leaderLanding;
    private DrawingEntity[] _holes = [];

    private bool AttachLeader(DrawingEntity leader, DrawingEntity[] sources, bool creating = false)
    {
        var tip = leader.Points[0];
        if (sources.Length == 0)
        {
            var visible = Drawing!.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
            sources = _viewFeatures.Query(Drawing, CadSelectionBounds.Around(tip, DistanceTolerance))
                .Where(e => e.IsViewVisible && visible.Contains(e.LayerId) && (creating || e.View?.Id == leader.View?.Id)).ToArray();
        }
        var holes = sources.Where(e => e.Kind == EntityKind.Circle).ToArray();
        if (leader.HoleCount > 0 && (holes.Length != leader.HoleCount || holes.Any(h =>
            Math.Abs(h.Radius - holes[0].Radius) > DistanceTolerance || h.View?.Id != holes[0].View?.Id))) return false;
        DrawingEntity? owner = null;
        DraftAttachment? link = null;
        foreach (var source in leader.HoleCount > 0 ? holes : sources)
        {
            if (source.Kind == EntityKind.Circle && Math.Abs(EntityGeometry.Distance(tip, source.Points[0]) - source.Radius) < DistanceTolerance)
            {
                if (owner != null) return false;
                owner = source;
                link = LeaderGeometry.HoleLink(source, leader.HoleCount > 0 ? holes : [source]);
                continue;
            }
            if (leader.HoleCount > 0) continue;
            var features = DraftLinks.Features(source);
            for (var i = 0; i < features.Count; i++)
            {
                if (EntityGeometry.Distance(features[i], tip) > DistanceTolerance) continue;
                if (owner != null) return false;
                owner = source;
                link = new(new(source.Id, i));
                break;
            }
        }
        if (owner == null) return false;
        leader.Attachment = link;
        leader.View = owner.View;
        if (leader.HoleCount > 0)
        {
            leader.Radius = owner.Radius;
            leader.MeasurementScale = owner.View?.Scale ?? 1;
        }
        return true;
    }

    public string LeaderPrompt => _holes.Length > 0 ? "Place the hole callout outside the nearest circle"
        : Anchor is null ? "Pick the arrow tip" : "Pick the landing, then type the note";

    private CommandResult BeginLeader()
    {
        if (Drawing is null) return CommandResult.Failure("Open a drawing first.");
        var selected = Drawing.Entities.Where(e => Selection.Contains(e.Id)).ToArray();
        if (selected.Length != Selection.Count || selected.Any(e => e.Kind != EntityKind.Circle || EntityInspection.Problem(e) is not null ||
            Math.Abs(e.Radius - selected[0].Radius) > DistanceTolerance))
            return CommandResult.Failure("Select equal circles for a hole callout, or clear the selection for a note.");
        ReturnToSelect();
        Tool = DrawingCommand.Leader;
        _holes = selected;
        return new(true, true, LeaderPrompt, CommandEffect.Tool);
    }

    public DrawingEntity? PreviewLeader(CadPoint target, string? note = null)
    {
        if (_holes.Length > 0)
        {
            var hole = _holes.MinBy(e => EntityGeometry.Distance(e.Points[0], target))!;
            var callout = LeaderGeometry.Callout(hole.Points[0], hole.Radius, _holes.Length, target);
            if (callout != null) InheritView(callout);
            return callout;
        }
        var landing = _leaderLanding ?? target;
        return Anchor is { } tip && tip != landing
            ? new DrawingEntity
            {
                Kind = EntityKind.Leader,
                Points = [tip, landing],
                Text = _leaderLanding.HasValue && !string.IsNullOrWhiteSpace(note) ? note.Trim() : "Note"
            } : null;
    }

    private CommandResult LeaderPoint(CadPoint point)
    {
        if (_holes.Length > 0)
            return PreviewLeader(point) is { } leader
                ? AddEntity(EntityKind.Leader, leader.Points, leader.Radius, holeCount: leader.HoleCount)
                : CommandResult.Failure("Place the callout outside the nearest hole.");
        if (Anchor is null) Anchor = point;
        else
        {
            if (Anchor == point) return CommandResult.Failure("Choose a landing away from the arrow tip.");
            _leaderLanding = point;
            return CommandResult.Pending("Enter the note and press Enter.");
        }
        return CommandResult.Pending(LeaderPrompt);
    }

    private CommandResult FinishLeader(CadPoint tip, CadPoint landing, string content) =>
        content.Any(char.IsControl) || !double.IsFinite(EntityGeometry.Distance(tip, landing))
            ? CommandResult.Failure("Choose finite points and a single-line note.")
            : AddEntity(EntityKind.Leader, [tip, landing], text: content);
}
