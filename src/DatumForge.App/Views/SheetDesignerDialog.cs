using DatumForge.Core.Commands;

namespace DatumForge.App.Views;

internal sealed class SheetDesignerDialog : DraftForm
{
    internal SheetDesignerDialog(DrawingCommandEngine engine, string operation)
        : base(engine, "Sheet Designer", "DfIconSheet", DraftCatalog.Sheet, operation)
    {
        Mode.SelectionChanged += (_, _) => UpdateActions();
        UpdateActions();
    }

    private bool CreatingSheet => Mode.SelectedItem as string == DraftCatalog.Sheet[0].Name;

    private void UpdateActions()
    {
        ApplyDraft.Content = CreatingSheet ? "Create sheet" : "Add row";
        FocusPreview.Content = CreatingSheet ? "Fit title block" : "Fit row";
    }

    private protected override Guid[] FocusIds(Guid[] selection)
    {
        if (!CreatingSheet || !ApplyDraft.IsEnabled) return selection;
        // Only the generated title block belongs to a view. Exclude both sheet borders.
        return PreviewCanvas.Drawing!.Entities.Where(e => e.View != null && selection.Contains(e.Id))
            .Select(e => e.Id).ToArray();
    }
}
