using System.Diagnostics;
using System.Drawing.Printing;
using System.Runtime.Versioning;
using DatumForge.Core.Models;
using SkiaSharp;

namespace DatumForge.App.Output;

internal interface ISheetPrinter
{
    Task<string[]> PrintersAsync();
    Task PrintAsync(IReadOnlyList<SheetScene> pages, string printer, int copies, string title);
}

internal sealed class SheetPrinter : ISheetPrinter
{
    public async Task<string[]> PrintersAsync()
    {
        if (OperatingSystem.IsWindows()) return await Task.Run(WindowsPrinters);
        if (!File.Exists("/usr/bin/lpstat") || !File.Exists("/usr/bin/lp")) return [];
        var output = await CupsAsync("/usr/bin/lpstat", ["-a"], null);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ')[0]).Where(s => s.Length > 0).Distinct().Order().ToArray();
    }

    [SupportedOSPlatform("windows")]
    private static string[] WindowsPrinters() => PrinterSettings.InstalledPrinters.Cast<string>().Order().ToArray();

    public async Task PrintAsync(IReadOnlyList<SheetScene> pages, string printer, int copies, string title)
    {
        if (pages.Count == 0 || pages.Any(p => p.Runs.Count == 0)) throw new InvalidOperationException("Choose sheets with printable content.");
        if (copies is < 1 or > 999) throw new ArgumentOutOfRangeException(nameof(copies));
        if (string.IsNullOrWhiteSpace(printer) || !(await PrintersAsync()).Contains(printer))
            throw new InvalidOperationException("Choose an installed printer.");
        if (OperatingSystem.IsWindows())
        {
            await SubmitWindowsAsync(pages, printer, copies, title);
            return;
        }

        // Separate mixed media jobs so CUPS receives the correct paper for each sheet.
        for (var start = 0; start < pages.Count;)
        {
            var sheet = pages[start].Sheet;
            var group = pages.Skip(start).TakeWhile(p => p.Sheet.Width == sheet.Width && p.Sheet.Height == sheet.Height).ToList();
            using var stream = new MemoryStream();
            SheetPdf.Write(stream, group, new(title, "", "", false));
            await CupsAsync("/usr/bin/lp", CupsArguments(sheet, printer, copies, title), stream);
            start += group.Count;
        }
    }

    internal static string[] CupsArguments(PaperSheet sheet, string printer, int copies, string title)
    {
        var media = sheet.Paper == "Custom"
            ? FormattableString.Invariant($"Custom.{sheet.CustomWidth}x{sheet.CustomHeight}mm") : sheet.Paper;
        return ["-d", printer, "-n", copies.ToString(System.Globalization.CultureInfo.InvariantCulture), "-t", title,
            "-o", $"media={media}", "-o", "print-scaling=none"];
    }

    private static async Task<string> CupsAsync(string executable, string[] arguments, MemoryStream? input)
    {
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardInput = input != null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in arguments) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Cannot start CUPS.");
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if (input != null)
        {
            input.Position = 0;
            await input.CopyToAsync(process.StandardInput.BaseStream);
            process.StandardInput.Close();
        }
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new IOException((await error).Trim());
        return await output;
    }

    [SupportedOSPlatform("windows")]
    private static Task SubmitWindowsAsync(IReadOnlyList<SheetScene> pages, string printer, int copies, string title) => Task.Run(() =>
    {
        using var document = new PrintDocument
        {
            DocumentName = title,
            PrintController = new StandardPrintController(),
            PrinterSettings = new PrinterSettings { PrinterName = printer, Copies = (short)copies }
        };
        var settings = document.PrinterSettings;
        if (!settings.IsValid) throw new InvalidOperationException("Printer unavailable.");
        if (settings.MaximumCopies < copies) throw new InvalidOperationException($"Choose at most {settings.MaximumCopies} copies.");
        var sizes = settings.PaperSizes.Cast<PaperSize>().ToArray();
        var index = 0;
        document.QueryPageSettings += (_, e) =>
        {
            var sheet = pages[index].Sheet;
            var (width, height) = PaperHundredths(sheet);
            e.PageSettings.PaperSize = sizes.FirstOrDefault(p => Math.Abs(p.Width - width) <= 1 && Math.Abs(p.Height - height) <= 1)
                ?? new PaperSize(sheet.Paper, width, height);
            e.PageSettings.Landscape = sheet.Width > sheet.Height;
            e.PageSettings.Margins = new Margins(0, 0, 0, 0);
            e.PageSettings.Color = settings.SupportsColor;
        };
        document.PrintPage += (_, e) =>
        {
            var scene = pages[index++];
            if (Math.Abs(e.PageBounds.Width - scene.Sheet.Width / .254) > 2 ||
                Math.Abs(e.PageBounds.Height - scene.Sheet.Height / .254) > 2)
                throw new InvalidOperationException($"The printer did not accept the requested paper for {scene.Sheet.Name}.");
            var graphics = e.Graphics!;
            graphics.TranslateTransform(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY);
            var density = Math.Min(600, Math.Min(graphics.DpiX, graphics.DpiY)) / 25.4;
            DrawBands(graphics, scene, density);
            e.HasMorePages = index < pages.Count;
        };
        document.Print();
    });

    internal static (int Width, int Height) PaperHundredths(PaperSheet sheet) =>
        ((int)Math.Round(Math.Min(sheet.Width, sheet.Height) / .254), (int)Math.Round(Math.Max(sheet.Width, sheet.Height) / .254));

    // Bound memory for large formats without reducing the printer's physical page scale.
    [SupportedOSPlatform("windows")]
    private static void DrawBands(System.Drawing.Graphics graphics, SheetScene scene, double density)
    {
        var width = (int)Math.Ceiling(scene.Sheet.Width * density);
        var height = (int)Math.Ceiling(scene.Sheet.Height * density);
        var unit = (float)(1 / (density * .254));
        var rows = Math.Clamp(4_000_000 / width, 16, 1024);
        for (var y = 0; y < height; y += rows)
        {
            var count = Math.Min(rows, height - y);
            using var pixels = new SKBitmap(width, count, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(pixels);
            canvas.Clear(SKColors.White);
            canvas.Translate(0, -y);
            canvas.Scale((float)density);
            scene.Draw(canvas);
            canvas.Flush();
            using var bitmap = new System.Drawing.Bitmap(width, count, pixels.RowBytes,
                System.Drawing.Imaging.PixelFormat.Format32bppPArgb, pixels.GetPixels());
            graphics.DrawImage(bitmap, 0, y * unit, width * unit, count * unit);
        }
    }
}
