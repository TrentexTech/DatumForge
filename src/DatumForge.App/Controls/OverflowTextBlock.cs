using Avalonia;
using Avalonia.Controls;

namespace DatumForge.App.Controls;

/// <summary>Offers keyboard and pointer access to the full label only while it is clipped.</summary>
public sealed class OverflowTextBlock : TextBlock
{
    public OverflowTextBlock() => Classes.Add("overflow");

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        var clipped = TextLayout.TextLines.Any(line => line.HasCollapsed);
        Focusable = clipped;
        if (!clipped && ToolTip.GetIsOpen(this)) ToolTip.SetIsOpen(this, false);
        ToolTip.SetTip(this, clipped ? Text : null);
        return size;
    }
}
