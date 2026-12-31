using DatumForge.Core.Commands;

namespace DatumForge.App.Views;

internal sealed class DrawingViewsDialog : DraftForm
{
    internal DrawingViewsDialog(DrawingCommandEngine engine, Guid? preferred = null, bool create = false)
        : base(engine, "Drawing views", "DfIconViews", DraftCatalog.Views, InitialTool(engine, preferred, create), preferred) { }

    private static string InitialTool(DrawingCommandEngine engine, Guid? preferred, bool create) =>
        !create && (preferred != null || engine.Drawing!.Views.Any(v => v.MemberIds.Any(engine.Selection.Contains)))
            ? "PLACEVIEW" : "VIEW";
}

internal sealed class ProjectionDialog(DrawingCommandEngine engine, string operation)
    : DraftForm(engine, "Projection", "DfIconProjection", DraftCatalog.Projection, operation);

internal sealed class SectionDialog(DrawingCommandEngine engine, string operation)
    : DraftForm(engine, "Sections", "DfIconSections", DraftCatalog.Sections, operation);

internal sealed class DetailDialog(DrawingCommandEngine engine, string operation)
    : DraftForm(engine, "Details", "DfIconDetails", DraftCatalog.Details, operation);

internal sealed class MechanicalSymbolsDialog(DrawingCommandEngine engine)
    : DraftForm(engine, "Mechanical symbols", "DfIconSymbols", DraftCatalog.Symbols);

internal sealed class AnnotationEditDialog(DrawingCommandEngine engine)
    : DraftForm(engine, "Edit annotations", "DfIconAnnotations", DraftCatalog.Annotations);
