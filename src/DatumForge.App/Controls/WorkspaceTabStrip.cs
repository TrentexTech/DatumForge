using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace DatumForge.App.Controls;

public sealed class WorkspaceTabStrip : ListBox
{
    protected override Type StyleKeyOverride => typeof(ListBox);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        e.NameScope.Get<Button>("TabOverflow").Click += ShowOverflow;
    }

    private void ShowOverflow(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || ItemsPanelRoot is not WorkspaceTabPanel panel) return;
        var menu = new MenuFlyout
        {
            Placement = Classes.Contains("layouts") ? PlacementMode.TopEdgeAlignedRight : PlacementMode.BottomEdgeAlignedRight
        };
        foreach (var tab in panel.HiddenTabs)
        {
            var title = AutomationProperties.GetName(tab);
            var entry = new MenuItem
            {
                // A literal label preserves underscores in file names.
                Header = new TextBlock { Text = title, MaxWidth = 420, TextWrapping = TextWrapping.Wrap }
            };
            AutomationProperties.SetName(entry, title);
            entry.Click += (_, _) =>
            {
                var index = IndexFromContainer(tab);
                if (index >= 0) SelectedIndex = index;
            };
            menu.Items.Add(entry);
        }
        if (menu.Items.Count > 0) menu.ShowAt(button);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Compare with the entire row, including the space occupied by the button.
        PseudoClasses.Set(":overflow", ItemsPanelRoot is WorkspaceTabPanel panel && panel.FullWidth > finalSize.Width);
        return base.ArrangeOverride(finalSize);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedIndexProperty) ItemsPanelRoot?.InvalidateArrange();
    }

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey)
    {
        var container = base.CreateContainerForItemOverride(item, index, recycleKey);
        ToolTip.AddToolTipOpeningHandler(container, OnTabTipOpening);
        return container;
    }

    private static void OnTabTipOpening(object? sender, CancelRoutedEventArgs e)
    {
        if (sender is not ListBoxItem item || e.Source != item) return;
        var label = item.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("tab-label"));
        // A dirty tab also explains its unsaved mark, even when the name fits.
        if (label is null || !Equals(label.Text, ToolTip.GetTip(item)) ||
            label.TextLayout.TextLines.Any(line => line.HasCollapsed)) return;
        e.Cancel = true;
    }
}

/// <summary>Keep a contiguous row of whole tabs, including the current selection.</summary>
public sealed class WorkspaceTabPanel : StackPanel
{
    private int _first;
    private int _last;
    internal double FullWidth { get; private set; }
    internal IEnumerable<Control> HiddenTabs => Children.Where((_, i) => i < _first || i > _last);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        if (FullWidth != size.Width)
        {
            FullWidth = size.Width;
            this.FindAncestorOfType<WorkspaceTabStrip>()?.InvalidateArrange();
        }
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count == 0 || FullWidth <= finalSize.Width)
        {
            _first = 0;
            _last = Children.Count - 1;
            return base.ArrangeOverride(finalSize);
        }

        // Keep visible tabs in place when clicked. Shift the row only to reveal a
        // hidden selection or to fill space after tabs are closed or resized.
        var selected = this.FindAncestorOfType<WorkspaceTabStrip>()?.SelectedIndex ?? 0;
        var previousFirst = _first;
        _first = _last = Math.Clamp(selected, 0, Children.Count - 1);
        double Width(int i) => Children[i].DesiredSize.Width;
        var width = Width(_first);
        while (_first > previousFirst && width + Spacing + Width(_first - 1) <= finalSize.Width)
            width += Spacing + Width(--_first);
        while (_last + 1 < Children.Count && width + Spacing + Width(_last + 1) <= finalSize.Width)
            width += Spacing + Width(++_last);
        while (_first > 0 && width + Spacing + Width(_first - 1) <= finalSize.Width)
            width += Spacing + Width(--_first);

        // Keep offscreen items in the panel for Left/Right keyboard navigation.
        double x = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            var w = Math.Min(Width(i), finalSize.Width);
            var visible = i >= _first && i <= _last;
            child.Arrange(new Rect(visible ? x : finalSize.Width, 0, w, finalSize.Height));
            if (visible) x += w + Spacing;
        }
        return finalSize;
    }
}
