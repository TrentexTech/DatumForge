using DatumForge.Core.Commands;

namespace DatumForge.App.Views;

internal sealed class DrawingViewsDialog : DraftForm
{
    internal DrawingViewsDialog(DrawingCommandEngine engine, Guid? preferred = null, bool create = false)
        : base(engine, "Drawing views", DraftCatalog.Views, InitialTool(engine, preferred, create), preferred) { }

    private static string InitialTool(DrawingCommandEngine engine, Guid? preferred, bool create) =>
        !create && (preferred != null || engine.Drawing!.Views.Any(v => v.MemberIds.Any(engine.Selection.Contains)))
            ? "PLACEVIEW" : "VIEW";
}

internal sealed class ProjectionDialog(DrawingCommandEngine engine, string operation)
    : DraftForm(engine, "Projection", DraftCatalog.Projection, operation);

internal sealed class SectionDialog(DrawingCommandEngine engine, string operation)
    : DraftForm(engine, "Sections", DraftCatalog.Sections, operation);

internal sealed class DetailDialog(DrawingCommandEngine engine, string operation)
    : DraftForm(engine, "Details", DraftCatalog.Details, operation);

internal sealed class HoleFeaturesDialog(DrawingCommandEngine engine)
    : DraftForm(engine, "Hole features", DraftCatalog.Holes);

internal sealed class MechanicalSymbolsDialog(DrawingCommandEngine engine)
    : DraftForm(engine, "Mechanical symbols", DraftCatalog.Symbols);

internal sealed class MechanicalDialog(DrawingCommandEngine engine, string? operation)
    : DraftForm(engine, "Mechanical drafting", DraftCatalog.Remaining, operation);
