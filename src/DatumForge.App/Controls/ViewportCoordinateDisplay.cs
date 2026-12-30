using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public static class ViewportCoordinateDisplay
{
    public static string Format(CadPoint? point) => point is { } value
        ? $"X: {DraftingNumbers.Compact(value.X)}   Y: {DraftingNumbers.Compact(value.Y)}"
        : "X: —   Y: —";
}
