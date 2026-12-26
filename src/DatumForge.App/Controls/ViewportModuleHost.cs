using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using DatumForge.App.ViewModels;
using DatumForge.Core.Commands;

namespace DatumForge.App.Controls;

public sealed class ViewportModuleHost : Grid
{
    private const double SplitterWidth = 6;

    public event EventHandler? TextEntryRequested;

    public static readonly StyledProperty<IEnumerable<ViewportModuleItemViewModel>?> ItemsSourceProperty =
        AvaloniaProperty.Register<ViewportModuleHost, IEnumerable<ViewportModuleItemViewModel>?>(nameof(ItemsSource));

    private INotifyCollectionChanged? _observableItems;
    private readonly List<ViewportModuleView> _moduleViews = [];
    private readonly List<ColumnDefinition> _moduleColumns = [];
    private List<ViewportModuleItemViewModel> _items = [];
    private int _flexibleModuleIndex = -1;
    private bool _viewerOnly;

    private ViewportModuleView? Viewer => _moduleViews.FirstOrDefault(view => view.ViewModel?.IsViewer == true);
    internal DrawingViewport? Canvas => Viewer?.Canvas;

    internal void SetViewerOnly(bool enabled)
    {
        _viewerOnly = enabled;
        var viewer = Viewer;
        foreach (var child in Children) child.IsVisible = !enabled || child == viewer;
        if (viewer is null) return;
        viewer.ShowHeader(!enabled);
        SetColumn(viewer, enabled ? 0 : _flexibleModuleIndex * 2);
        SetColumnSpan(viewer, enabled ? ColumnDefinitions.Count : 1);
    }

    static ViewportModuleHost()
    {
        ItemsSourceProperty.Changed.AddClassHandler<ViewportModuleHost>((host, args) =>
            host.OnItemsSourceChanged(args.OldValue as IEnumerable<ViewportModuleItemViewModel>,
                args.NewValue as IEnumerable<ViewportModuleItemViewModel>));
    }

    public IEnumerable<ViewportModuleItemViewModel>? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public CommandResult? SubmitCoordinate(string? input) =>
        Viewer?.SubmitCoordinate(input);

    public bool HandleEscape() => Viewer?.HandleEscape() == true;

    private void OnItemsSourceChanged(IEnumerable<ViewportModuleItemViewModel>? oldValue,
        IEnumerable<ViewportModuleItemViewModel>? newValue)
    {
        if (_observableItems is not null) _observableItems.CollectionChanged -= Items_CollectionChanged;
        _observableItems = newValue as INotifyCollectionChanged;
        if (_observableItems is not null) _observableItems.CollectionChanged += Items_CollectionChanged;
        Rebuild(newValue);
    }

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild(ItemsSource);

    private void Rebuild(IEnumerable<ViewportModuleItemViewModel>? items)
    {
        Children.Clear();
        ColumnDefinitions.Clear();
        _moduleViews.Clear();
        _moduleColumns.Clear();
        _items = items?.ToList() ?? [];
        _flexibleModuleIndex = _items.FindIndex(item => item.IsViewer);
        if (_flexibleModuleIndex < 0 && _items.Count > 0) _flexibleModuleIndex = _items.Count - 1;

        for (var index = 0; index < _items.Count; index++)
        {
            var item = _items[index];
            var isFlexible = index == _flexibleModuleIndex;
            var width = isFlexible
                ? new GridLength(1, GridUnitType.Star)
                : new GridLength(item.Definition.Size, GridUnitType.Pixel);
            var column = new ColumnDefinition(width)
            {
                MinWidth = item.IsViewer ? 320 : 160
            };
            ColumnDefinitions.Add(column);
            _moduleColumns.Add(column);

            var view = new ViewportModuleView { DataContext = item };
            view.TextEntryRequested += (_, _) => TextEntryRequested?.Invoke(this, EventArgs.Empty);
            SetColumn(view, index * 2);
            Children.Add(view);
            _moduleViews.Add(view);

            if (index == _items.Count - 1) continue;
            ColumnDefinitions.Add(new ColumnDefinition(new GridLength(SplitterWidth, GridUnitType.Pixel)));
            var splitter = new GridSplitter
            {
                Width = SplitterWidth,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                ResizeDirection = GridResizeDirection.Columns,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext
            };
            AutomationProperties.SetName(splitter, $"Resize {item.Title} and {_items[index + 1].Title}");
            AutomationProperties.SetHelpText(splitter, "Drag or use the Left and Right arrow keys.");
            splitter.DragCompleted += (_, _) => CaptureSizes();
            splitter.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Handled && e.Key is Key.Left or Key.Right)
                    Dispatcher.UIThread.Post(CaptureSizes, DispatcherPriority.Loaded);
            }, handledEventsToo: true);
            SetColumn(splitter, index * 2 + 1);
            Children.Add(splitter);
        }
        if (_viewerOnly) SetViewerOnly(true);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // A layout saved on a wide monitor can otherwise push the last module offscreen.
        // Cap the fixed columns for this window without overwriting their preferred widths.
        var fixedCount = _moduleColumns.Count - 1;
        if (fixedCount > 0 && double.IsFinite(availableSize.Width))
        {
            var flexible = _moduleColumns[_flexibleModuleIndex];
            var budget = availableSize.Width - flexible.MinWidth - fixedCount * SplitterWidth;
            var requested = _moduleColumns.Where(c => c != flexible).Sum(c => c.Width.Value);
            foreach (var column in _moduleColumns)
            {
                if (column == flexible) continue;
                var other = requested - column.Width.Value;
                column.MaxWidth = requested <= budget
                    ? double.PositiveInfinity
                    : Math.Max(column.MinWidth, Math.Max(budget / fixedCount, budget - other));
            }
        }
        return base.MeasureOverride(availableSize);
    }

    private void CaptureSizes()
    {
        if (_items.Count == 0) return;
        var sizes = new List<(ViewportModuleItemViewModel Module, double Size)>();
        for (var index = 0; index < _items.Count; index++)
        {
            if (index == _flexibleModuleIndex) continue;
            sizes.Add((_items[index], _moduleColumns[index].ActualWidth));
        }

        _items[0].Owner.PersistViewportModuleSizes(sizes);
    }
}
