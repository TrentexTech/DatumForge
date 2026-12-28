using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public sealed record CommandTip(string Title, string Description);

public partial class MainViewModel
{
    public IReadOnlyDictionary<string, CommandTip> ToolTips { get; private set; }

    public CommandTip ImportDrawingTip => new("Import drawing", HasProject
        ? "Copy a standalone drawing into the active project."
        : "Open or create a project to import a drawing.");
    public CommandTip EraseToolTip => HasDrawing ? ToolTips["Erase"]
        : new(ToolTips["Erase"].Title, "Open a drawing to erase objects.");

    public CommandTip AddViewerTip => ModuleTip("Viewer", CanAddViewerModule);
    public CommandTip AddLayersTip => ModuleTip("Layers", CanAddLayersModule);
    public CommandTip AddPropertiesTip => ModuleTip("Properties", CanAddPropertiesModule);

    private CommandTip ModuleTip(string name, bool canAdd) => new($"Add {name} module",
        !HasLayout ? "Open a drawing to add modules." :
        canAdd ? $"Add {name} to the current layout." : $"This layout already includes {name}.");

    private Dictionary<string, CommandTip> BuildToolTips()
    {
        CommandTip Tip(string id, string name, string description) => new(BuildShortcutToolTip(name, id), description);

        return new()
        {
            ["Line"] = Tip(KeyBindingDefaults.Line, "Line", "Pick a start point and an end point."),
            ["Bezier"] = Tip(KeyBindingDefaults.Bezier, "Bézier", "Pick the start, two control handles and the end. Drag the round handles to reshape the curve."),
            ["Spline"] = Tip(KeyBindingDefaults.Spline, "Spline", "Pick three or more fit points. Backspace removes the last point, Enter finishes and Ctrl+Enter closes the curve."),
            ["Polyline"] = Tip(KeyBindingDefaults.Polyline, "Polyline", "Pick vertices on the canvas. Backspace removes the last vertex, Enter finishes and Ctrl+Enter closes the shape."),
            ["CommandBar"] = Tip(KeyBindingDefaults.CommandBar, "Command bar", "Up and Down recall recent entries. Enter submits, Shift+Enter adds a line. Paste several commands to run a script."),
            ["Circle"] = Tip(KeyBindingDefaults.Circle, "Circle", "Pick the center, then pick a point or enter a radius."),
            ["EllipticalArc"] = Tip(KeyBindingDefaults.EllipticalArc, "Elliptical arc", "Set the center and both axes, then pick the start and end counterclockwise. Enter a negative sweep for clockwise."),
            ["Ellipse"] = Tip(KeyBindingDefaults.Ellipse, "Ellipse", "Pick the center and first axis tip, then pick the perpendicular extent or enter a second radius."),
            ["Polygon"] = Tip(KeyBindingDefaults.Polygon, "Polygon", "Choose the number of sides and draw a regular, closed polyline by center and radius or by edge."),
            ["Rectangle"] = Tip(KeyBindingDefaults.Rectangle, "Rectangle", "Pick two opposite corners."),
            ["CenterMark"] = Tip(KeyBindingDefaults.CenterMark, "Center mark", "Select circles or arcs first, or pick the center and an arm tip."),
            ["Centerline"] = Tip(KeyBindingDefaults.Centerline, "Centerline", "Select two parallel lines or circular features first, or pick two endpoints."),
            ["Leader"] = Tip(KeyBindingDefaults.Leader, "Leader", "Pick the tip and landing, then type a note. Select equal circles first for a hole callout."),
            ["Text"] = Tip(KeyBindingDefaults.Text, "Text", "Pick a point, type the label and preview its height and alignment. Press Enter to place."),
            ["Dimension"] = Tip(KeyBindingDefaults.Dimension, "Aligned dimension", "Measure along two points, then place the dimension line (DAL)."),
            ["DimHorizontal"] = Tip(KeyBindingDefaults.DimHorizontal, "Horizontal dimension", "Measure the difference in X, then place the dimension line (DHO)."),
            ["DimVertical"] = Tip(KeyBindingDefaults.DimVertical, "Vertical dimension", "Measure the difference in Y, then place the dimension line (DVE)."),
            ["DimRadius"] = Tip(KeyBindingDefaults.DimRadius, "Radius dimension", "Pick a circle or arc, then place its radius label (DRA)."),
            ["DimDiameter"] = Tip(KeyBindingDefaults.DimDiameter, "Diameter dimension", "Pick a circle, then place its diameter label (DDI)."),
            ["DimAngular"] = Tip(KeyBindingDefaults.DimAngular, "Angular dimension", "Pick two lines, then place the angle arc (DAN)."),
            ["DimAngular3P"] = Tip(KeyBindingDefaults.DimAngular3P, "Three-point angular dimension", "Pick the first point, vertex and second point, then place the angle arc (DAN3)."),
            ["Select"] = Tip(KeyBindingDefaults.Select, "Select", "Click an object or drag a selection window. Press Space on the canvas to restart the last interactive tool."),
            ["Move"] = Tip(KeyBindingDefaults.Move, "Move", "Pick a base point and destination for the selected objects."),
            ["Copy"] = Tip(KeyBindingDefaults.Copy, "Copy", "Pick a base point and destination for the copies."),
            ["Rotate"] = Tip(KeyBindingDefaults.Rotate, "Rotate", "Rotate around the selection center."),
            ["Scale"] = Tip(KeyBindingDefaults.Scale, "Scale", "Resize around the selection center."),
            ["Mirror"] = Tip(KeyBindingDefaults.Mirror, "Mirror", "Pick two points to define the mirror axis."),
            ["Stretch"] = Tip(KeyBindingDefaults.Stretch, "Stretch", "Drag a box around vertices or click a shared endpoint. Press Enter, then pick the base and target points."),
            ["Array"] = Tip(KeyBindingDefaults.Array, "Array", "Repeat the selection in a line, grid or circle. Set the pattern and counts beside the command field, then pick the spacing or center."),
            ["Split"] = Tip(KeyBindingDefaults.Split, "Split", "Pick one point on an open path or two on a closed shape. Ellipse pieces stay editable as elliptical arcs."),
            ["Trim"] = Tip(KeyBindingDefaults.Trim, "Trim", "Remove part of an object up to visible intersections. A trimmed ellipse stays editable as an elliptical arc."),
            ["Extend"] = Tip(KeyBindingDefaults.Extend, "Extend", "Extend the picked end of a line, arc or open polyline to the next visible boundary."),
            ["Offset"] = Tip(KeyBindingDefaults.Offset, "Offset", "Enter a distance and pick a side. An ellipse produces an approximate parallel polyline."),
            ["Fillet"] = Tip(KeyBindingDefaults.Fillet, "Fillet", "Choose a polyline, rectangle or two lines, enter a radius and pick the corner to round."),
            ["Chamfer"] = Tip(KeyBindingDefaults.Chamfer, "Chamfer", "Choose a polyline, rectangle or two lines. Enter one distance or press Tab for a second, then pick the corner to bevel."),
            ["Join"] = Tip(KeyBindingDefaults.Join, "Join", "Connect lines, arcs, open polylines, splines and Bézier curves. Joining Bézier curves preserves their handles. Mixed paths use straight segments."),
            ["Explode"] = Tip(KeyBindingDefaults.Explode, "Explode", "Split circles into two arcs and paths into lines. Arcs, ellipses, splines and single Bézier spans become approximate line segments."),
            ["Erase"] = Tip(KeyBindingDefaults.Erase, "Erase", "Remove selected objects from the drawing.")
        };
    }
}
