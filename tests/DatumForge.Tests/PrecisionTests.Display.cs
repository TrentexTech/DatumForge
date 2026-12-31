using DatumForge.App.Controls;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class PrecisionTests
{
    [Theory]
    [InlineData(null, "0.0004 m")]
    [InlineData(0, "0.0004 m")]
    [InlineData(3, "0.0004 m")]
    [InlineData(6, "0.000400 m")]
    [InlineData(7, "0.0004000 m")]
    [InlineData(12, "0.000400000000 m")]
    public async Task SubmillimeterFeaturesSurviveStyleAndFileRoundTrips(int? precision, string label)
    {
        Drawing.Units = DrawingUnits.Meters;
        Run("DIM 0,0 0.0004,0");
        var style = new DimensionStyle(Precision: precision);
        Drawing.DimensionStyle = style;
        var svg = SvgDrawingExporter.Create(Drawing);
        Assert.Equal(label, svg.Descendants().Single(e => e.Name.LocalName == "text").Value);
        var imported = SvgDrawingImporter.Parse(svg.ToString()).Drawing;
        Assert.Equal(style, imported.DimensionStyle);
        Assert.Equal(Drawing.Entities.Single().Points, imported.Entities.Single().Points);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "Precision.dfdraw");
            var store = new ProjectStore();
            await store.SaveNewDrawingAsync(path, Drawing);
            var loaded = await store.LoadDrawingAsync(path);
            Assert.Equal(precision > 6 ? 19 : 18, loaded.FormatVersion);
            Assert.Equal(style, loaded.DimensionStyle);
            Assert.Equal(Drawing.Entities.Single().Points, loaded.Entities.Single().Points);
            loaded.DimensionStyle = style with { Precision = 6 };
            await store.SaveDrawingAsync(path, loaded);
            Assert.Equal(18, (await store.LoadDrawingAsync(path)).FormatVersion);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public async Task RecoveryKeepsExtendedPrecisionAndRejectsFutureFormats()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            Drawing.DimensionStyle = DimensionStyle.Technical with { Precision = 12 };
            using (var writer = new DrawingRecoveryStore(directory.FullName))
                await writer.WriteAsync(Drawing);
            using var reader = new DrawingRecoveryStore(directory.FullName);
            var recovered = Assert.Single(await reader.RecoverAsync());
            Assert.Equal(19, recovered.FormatVersion);
            Assert.Equal(Drawing.DimensionStyle, recovered.DimensionStyle);
            var path = Path.Combine(directory.FullName, "Future.dfdraw");
            await File.WriteAllTextAsync(path, """{"formatVersion":22,"dimensionStyle":{"precision":12}}""");
            var error = await Assert.ThrowsAsync<InvalidDataException>(() => new ProjectStore().LoadDrawingAsync(path));
            Assert.Contains("supports up to 21", error.Message);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void ReadoutsPreserveSmallSignedValuesAndRealZero()
    {
        Assert.Equal("X: 0.0004   Y: -0.0004", ViewportCoordinateDisplay.Format(new(.0004, -.0004)));
        Assert.Equal("0.00123 m", DimensionGeometry.FormatLength(.001234, DrawingUnits.Meters));
        Assert.Equal("0", DraftingNumbers.Compact(-0d));
        Assert.Equal("100", DraftingNumbers.Compact(100, 0));
        Assert.Equal("0.4", DraftingNumbers.Compact(.4, 0));
        Assert.Equal("1E-15", DraftingNumbers.Compact(1e-15));
        Assert.Equal("0.00 mm", DimensionGeometry.Label(default, DrawingUnits.Millimeters, new(Precision: 2)));
        Assert.Equal("Ø1E-15 ±0.01 mm", DimensionGeometry.DisplayLabel(
            new(default, default, default, 1e-15, Kind: DimensionKind.Diameter),
            DrawingUnits.Millimeters, new(Precision: 12), "<> ±0.01"));
    }
}
