using System.Globalization;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class PrecisionTests
{
    [Theory]
    [InlineData(DrawingUnits.Millimeters, "de-DE")]
    [InlineData(DrawingUnits.Centimeters, "en-US")]
    [InlineData(DrawingUnits.Meters, "fr-FR")]
    [InlineData(DrawingUnits.Inches, "de-DE")]
    [InlineData(DrawingUnits.Feet, "en-US")]
    public async Task NativeAndSvgRetainCoordinatesDespiteCoarseDisplayPrecision(DrawingUnits units, string culture)
    {
        var directory = Directory.CreateTempSubdirectory("DatumForge.Precision.");
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Drawing.Units = units;
            Drawing.DimensionStyle = new(Precision: 0);
            Run("LINE 1.2345678901234567,0.0004 12345.678901234567,-2.675");
            Run("CIRCLE 2.675,1.2345 R0.012345678901234567");
            var path = Path.Combine(directory.FullName, "Exact.dfdraw");
            var store = new ProjectStore();
            await store.SaveNewDrawingAsync(path, Drawing);
            var drawing = await store.LoadDrawingAsync(path);
            for (var pass = 0; pass < 3; pass++)
            {
                Assert.Equal(units, drawing.Units);
                Assert.Equal(0, drawing.DimensionStyle.Precision);
                var line = drawing.Entities[0];
                var circle = drawing.Entities[1];
                Assert.Equal(new CadPoint(1.2345678901234567, .0004), line.Points[0]);
                Assert.Equal(new CadPoint(12345.678901234567, -2.675), line.Points[1]);
                Assert.Equal(new CadPoint(2.675, 1.2345), circle.Points[0]);
                Assert.Equal(.012345678901234567, circle.Radius);
                if (pass == 2) break;
                var result = SvgDrawingImporter.Parse(SvgDrawingExporter.Create(drawing).ToString());
                Assert.Empty(result.Warnings);
                drawing = result.Drawing;
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            directory.Delete(true);
        }
    }
}
