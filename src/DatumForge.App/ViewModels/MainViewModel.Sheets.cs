using DatumForge.App.Output;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    internal sealed class SheetOutput
    {
        private readonly MainViewModel _owner;
        private readonly DrawingTabViewModel _active;
        private readonly ProjectWorkspace? _workspace;
        public List<PaperSheet> Sheets { get; }
        public Dictionary<Guid, DrawingDocument> Drawings { get; }
        public int PageIndex { get; set; }
        public int ViewIndex { get; set; }
        public PaperSheet Page => Sheets[PageIndex];
        public PaperViewport View => Page.Viewports[ViewIndex];
        public string Title => _workspace?.Project.Name ?? _active.Name;
        public string Author => _workspace?.Project.Settings.Author ?? "";
        public IReadOnlyList<PrintPreset> Presets => _owner.UserSettings.PrintPresets;

        public SheetOutput(MainViewModel owner)
        {
            _owner = owner;
            _active = owner.SelectedDrawingTab ?? throw new InvalidOperationException("Open a drawing to set up sheet output.");
            _workspace = _active.IsStandalone ? null : owner.SelectedProjectTab?.Workspace;
            var snapshot = ProjectStore.Clone(_workspace == null
                ? new(null, [_active.Document]) : DocumentSnapshot.Capture(_workspace));
            Drawings = snapshot.Drawings.ToDictionary(d => d.Id);
            Sheets = snapshot.Project?.Sheets ?? snapshot.Drawings.Single().Sheets;
            if (Sheets.Count == 0)
                foreach (var drawing in snapshot.Drawings) Sheets.Add(DefaultSheet(drawing));
            PageIndex = Math.Max(0, Sheets.FindIndex(s => s.Viewports.Any(v => v.DrawingId == _active.Document.Id)));
        }

        private static PaperSheet DefaultSheet(DrawingDocument drawing)
        {
            var paper = new PaperSheet { Name = drawing.Name };
            return paper with { Viewports = [paper.FullViewport(drawing.Id)] };
        }

        public void AddSheet()
        {
            var number = Sheets.Count + 1;
            var sheet = DefaultSheet(Drawings[_active.Document.Id]) with { Name = $"Sheet {number}", Number = $"{number:000}" };
            Sheets.Add(sheet);
            PageIndex = Sheets.Count - 1;
            ViewIndex = 0;
        }

        public void RemoveSheet()
        {
            if (Sheets.Count <= 1) throw new InvalidOperationException("Keep at least one sheet.");
            Sheets.RemoveAt(PageIndex);
            PageIndex = Math.Min(PageIndex, Sheets.Count - 1);
            ViewIndex = 0;
        }

        public void AddViewport()
        {
            if (View.Locked) throw new InvalidOperationException("Unlock the viewport before splitting it.");
            var width = (View.Width - 4) / 2;
            if (width < 1) throw new InvalidOperationException("Increase the viewport width before splitting it.");
            var first = View with { Width = width };
            var second = first with { X = first.X + width + 4, HiddenLayers = [.. first.HiddenLayers] };
            Page.Viewports[ViewIndex] = first;
            Page.Viewports.Add(second);
            ViewIndex = Page.Viewports.Count - 1;
        }

        public void RemoveViewport()
        {
            if (View.Locked || Page.Viewports.Count <= 1) throw new InvalidOperationException("Keep at least one viewport and unlock it before removing.");
            Page.Viewports.RemoveAt(ViewIndex);
            ViewIndex = Math.Min(ViewIndex, Page.Viewports.Count - 1);
        }

        public void UpdateViewport(PaperViewport viewport)
        {
            if (View.Locked && (viewport with { Locked = true }) != View)
                throw new InvalidOperationException("Unlock the viewport before editing it.");
            var views = Page.Viewports.ToList();
            views[ViewIndex] = viewport;
            var next = Page with { Viewports = views };
            next.Validate();
            Sheets[PageIndex] = next;
        }

        public void UpdatePaper(PaperSheet paper)
        {
            var before = Page.FullViewport(Guid.Empty);
            var after = paper.FullViewport(Guid.Empty);
            // Preserve relative placement across paper changes. A locked rectangle stays at its exact coordinates.
            if (before.X != after.X || before.Y != after.Y || before.Width != after.Width || before.Height != after.Height)
            {
                var sx = after.Width / before.Width;
                var sy = after.Height / before.Height;
                paper = paper with
                {
                    Viewports = Page.Viewports.Select(v => v.Locked ? v : v with
                    {
                        X = after.X + (v.X - before.X) * sx,
                        Y = after.Y + (v.Y - before.Y) * sy,
                        Width = v.Width * sx,
                        Height = v.Height * sy
                    }).ToList()
                };
            }
            paper.Validate();
            Sheets[PageIndex] = paper;
        }

        public void Apply()
        {
            if (_owner.SelectedDrawingTab != _active || _active.IsSaving || _workspace?.IsSaving == true)
                throw new InvalidOperationException("The drawing changed or is saving. Reopen sheet output.");
            PaperSheet.ValidateAll(Sheets);
            var copy = Sheets.Select(s => s with
            {
                Viewports = s.Viewports.Select(v => v with { HiddenLayers = [.. v.HiddenLayers] }).ToList()
            }).ToList();
            if (_workspace != null) _workspace.Project.Sheets = copy;
            else _active.Document.Sheets = copy;
            _owner.MarkActiveWorkDirty();
            _owner.StatusText = $"Applied {Sheets.Count} sheet layouts · save to keep them";
        }

        public async Task SavePresetAsync(PrintPreset preset)
        {
            if (!preset.IsValid) throw new InvalidDataException("Check the preset name, scale and copies.");
            var previous = _owner.UserSettings.PrintPresets;
            _owner.UserSettings.PrintPresets = [preset, .. previous.Where(p => !p.Name.Equals(preset.Name, StringComparison.OrdinalIgnoreCase))];
            try { await _owner.SaveUserSettingsAsync(); }
            catch { _owner.UserSettings.PrintPresets = previous; throw; }
        }

        public async Task OutputAsync(IEnumerable<PaperSheet> selected, PrintPreset options,
            PdfDetails details, string? pdfPath, ISheetPrinter printer)
        {
            var selection = selected.ToList();
            if (selection.Count == 0) throw new InvalidOperationException("Select at least one sheet.");
            var pages = new List<SheetScene>();
            try
            {
                await Task.Run(() =>
                {
                    foreach (var sheet in selection)
                        pages.Add(SheetScene.Create(sheet, Drawings, options.Color, options.Percent));
                    if (pdfPath != null) SheetPdf.Save(pdfPath, pages, details);
                });
                if (pdfPath == null) await printer.PrintAsync(pages, options.Printer, options.Copies, details.Title);
            }
            finally { foreach (var page in pages) page.Dispose(); }
        }
    }
}
