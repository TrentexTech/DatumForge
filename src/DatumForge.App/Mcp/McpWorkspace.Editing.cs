using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using DatumForge.App.Controls;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using ModelContextProtocol.Protocol;

namespace DatumForge.App.Mcp;

internal sealed partial class McpWorkspace
{
    private Task<CallToolResult> CreateDrawing(CancellationToken token) => Edit(token, null, () =>
    {
        Owner.NewTemporaryDrawing();
        return Result(Tab(Owner.SelectedDrawingTab!));
    });

    private Task<CallToolResult> Activate(Guid drawingId, CancellationToken token) => Edit(token, null, () =>
    {
        var matches = (from project in Owner.ProjectTabs
                       from tab in project.Drawings
                       where tab.Document.Id == drawingId
                       select (project, tab)).ToArray();
        if (matches.Length != 1) return Error("Choose a unique, open drawing ID.");
        Owner.SelectedProjectTab = matches[0].project;
        Owner.SelectedDrawingTab = matches[0].tab;
        return Result(Tab(matches[0].tab));
    });

    private Task<CallToolResult> Save(Guid drawingId, CancellationToken token) => Dispatch(token, async () =>
    {
        var tab = Owner.SelectedDrawingTab!;
        if (!await Owner.SaveActiveAsync()) return Error("Save failed or was cancelled. Check the desktop status.");
        return Result(Tab(tab));
    }, drawingId, changing: true);

    private Task<CallToolResult> ExecuteScript(Guid drawingId, string script, CancellationToken token) =>
        Edit(token, drawingId, () => Script(script));

    private CallToolResult Script(string script)
    {
        if (string.IsNullOrWhiteSpace(script) || script.Length > 262144)
            return Error("Supply a nonempty script of up to 262144 characters.");
        var result = Owner.RunScript(script);
        return Result(new
        {
            drawingId = Drawing.Id,
            entityCount = Drawing.Entities.Count,
            result.CommandsCompleted,
            result.RolledBack,
            result.Message,
            result.LastOutput,
            result.Report,
            result.Error
        }, !result.Success);
    }

    private static bool Single(string command, out DrawingCommand kind)
    {
        kind = default;
        return !string.IsNullOrWhiteSpace(command) && command.AsSpan().IndexOfAny('\r', '\n') < 0 &&
            DrawingCommands.TrySplit(command, out kind, out _);
    }

    private Task<CallToolResult> CreateEntity(Guid drawingId, string command, CancellationToken token) =>
        Edit(token, drawingId, () =>
        {
            if (!Single(command, out var kind) || kind is not (DrawingCommand.Line or DrawingCommand.Arc or
                DrawingCommand.Polyline or DrawingCommand.Circle or DrawingCommand.Rectangle or DrawingCommand.Text) &&
                !DrawingCommands.IsDimension(kind))
                return Error("Supply a single complete drawing command.");
            var result = Script(command);
            return result.IsError == true ? result : Result(new { drawingId, number = Drawing.Entities.Count, entity = Drawing.Entities[^1] });
        });

    private Task<CallToolResult> ModifyEntity(Guid drawingId, Guid entityId, string command, CancellationToken token) =>
        Edit(token, drawingId, () =>
        {
            if (!Single(command, out var kind) || kind is not (DrawingCommand.Move or DrawingCommand.Copy or
                DrawingCommand.Rotate or DrawingCommand.Scale or DrawingCommand.Mirror or DrawingCommand.Split or
                DrawingCommand.Trim or DrawingCommand.Extend or DrawingCommand.Erase or DrawingCommand.Set))
                return Error("Supply one transform, SPLIT, TRIM, EXTEND, SET or ERASE.");
            var index = Drawing.Entities.FindIndex(e => e.Id == entityId);
            if (index < 0) return Error("The requested entity is missing.");
            return Script($"SELECT #{index + 1}\n{command}");
        });

    private Task<CallToolResult> CreateLayer(Guid drawingId, string name, CancellationToken token,
        string? color = null, double? weight = null, string? lineType = null) =>
        Edit(token, drawingId, () =>
        {
            if (new[] { name, color, lineType }.Any(value => value?.Any(char.IsControl) == true) || string.IsNullOrWhiteSpace(name))
                return Error("Supply a layer name and single-line properties.");
            static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
            var command = "LAYER CREATE " + Quote(name);
            if (color is not null) command += " COLOR " + Quote(color);
            if (weight.HasValue) command += FormattableString.Invariant($" WEIGHT {weight:R}");
            if (lineType is not null) command += " TYPE " + Quote(lineType);
            var result = Script(command);
            return result.IsError == true ? result : Result(new { drawingId, layer = Drawing.GetActiveLayer() });
        });

    private Task<CallToolResult> Undo(Guid drawingId, CancellationToken token) =>
        Edit(token, drawingId, () => History(DrawingCommand.Undo));

    private Task<CallToolResult> Redo(Guid drawingId, CancellationToken token) =>
        Edit(token, drawingId, () => History(DrawingCommand.Redo));

    private CallToolResult History(DrawingCommand command)
    {
        var result = Owner.Commands.Execute(command);
        return Result(new { drawingId = Drawing.Id, result.Message, entityCount = Drawing.Entities.Count }, !result.Success);
    }

    private DrawingViewport? Viewer()
    {
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<DrawingViewport>().FirstOrDefault(view =>
            view.IsEffectivelyVisible && view.Drawing == Drawing && view.Layout == Owner.SelectedLayout &&
            view.Bounds.Width > 0 && view.Bounds.Height > 0);
    }

    private Task<CallToolResult> Fit(Guid drawingId, CancellationToken token) => Edit(token, drawingId, () =>
    {
        if (Viewer() is not { Layout: { } layout } viewer) return Error("No drawing viewport is visible.");
        if (EntityGeometry.VisibleBounds(Drawing) is not { } box) return Error("No visible geometry to fit.");
        var width = box.Right - box.Left;
        var height = box.Top - box.Bottom;
        if (!double.IsFinite(width) || !double.IsFinite(height)) return Error("Drawing bounds exceed the viewport range.");
        var scale = .9 * Math.Min(viewer.Bounds.Width / width, viewer.Bounds.Height / height);
        layout.Zoom = Math.Clamp(scale, ViewportNavigation.MinimumZoom, ViewportNavigation.MaximumZoom);
        layout.Pan = new CadPoint(-box.Left - width / 2, -box.Bottom - height / 2);
        viewer.InvalidateVisual();
        Owner.NotifyViewportChanged();
        return Result(new { drawingId, layout.Pan, layout.Zoom });
    });

    private Task<CallToolResult> Capture(CancellationToken token) => Read(token, () =>
    {
        if (Viewer() is not { } viewer) return Error("No drawing viewport is visible.");
        var scale = Math.Min(1, Math.Min(1600 / viewer.Bounds.Width, 1000 / viewer.Bounds.Height));
        var size = new PixelSize((int)Math.Ceiling(viewer.Bounds.Width * scale), (int)Math.Ceiling(viewer.Bounds.Height * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(viewer);
        using var output = new MemoryStream();
        bitmap.Save(output, PngBitmapEncoderOptions.Default);
        return new CallToolResult { Content = [ImageContentBlock.FromBytes(output.ToArray(), "image/png")] };
    });
}
