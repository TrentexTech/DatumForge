using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

internal sealed partial class FontSettingViewModel(
    string title, string sample, string sizeLabel, string family, double size,
    string defaultFamily, double defaultSize, string[] families, IEnumerable<double> sizes,
    Action<string, double> update, bool drawing = false) : ViewModelBase
{
    public string Title => title;
    public string Sample => sample;
    public string SizeLabel => sizeLabel;
    public string FamilyLabel => $"{title} font";
    public string SizeName => $"{title} {sizeLabel.ToLowerInvariant()}";
    public string ResetLabel => $"Reset {title.ToLowerInvariant()} to {defaultFamily}, {defaultSize}";
    public IReadOnlyList<string> Families { get; private set; } = families.Contains(family) ? families : [family, .. families];
    public IReadOnlyList<double> Sizes { get; } = sizes.Append(size).Distinct().Order().ToArray();

    public string Family
    {
        get;
        set
        {
            if (string.IsNullOrEmpty(value) || !SetProperty(ref field, value)) return;
            PreviewFont = AppFonts.Resolve(value, defaultFamily);
            OnPropertyChanged(nameof(PreviewFont));
            OnPropertyChanged(nameof(Missing));
            OnPropertyChanged(nameof(FallbackMessage));
            Changed();
        }
    } = family;

    public double Size
    {
        get;
        set
        {
            if (!Sizes.Contains(value) || !SetProperty(ref field, value)) return;
            OnPropertyChanged(nameof(PreviewSize));
            Changed();
        }
    } = size;

    public bool IsCustom => Family != defaultFamily || Size != defaultSize;
    public bool Missing => !PreviewFont.FamilyNames.PrimaryFamilyName.Equals(Family, StringComparison.OrdinalIgnoreCase);
    public string FallbackMessage => $"Font unavailable on this computer. Using {PreviewFont.FamilyNames.PrimaryFamilyName}.";
    public FontFamily PreviewFont { get; private set; } = AppFonts.Resolve(family, defaultFamily);
    // Keep every physical height distinguishable in a small on-screen sample.
    public double PreviewSize => drawing ? 11 + 4 * Math.Sqrt(Size) : Size;

    private void Changed()
    {
        OnPropertyChanged(nameof(IsCustom));
        update(Family, Size);
    }

    [RelayCommand]
    private void Reset()
    {
        // A replaceable default can be missing. Keep its name visible alongside the fallback hint.
        if (!Families.Contains(defaultFamily))
        {
            Families = [defaultFamily, .. families];
            OnPropertyChanged(nameof(Families));
        }
        Family = defaultFamily;
        Size = defaultSize;
    }
}

public partial class SettingsViewModel
{
    internal FontSettingViewModel[] CreateFontSettings()
    {
        var fonts = AppFonts.Families.ToArray();
        var defaults = new TypographyPreferences();
        return
        [
            new("Interface", "Layer properties   ·   Drawing 01", "Body size",
                Typography.InterfaceFont, Typography.InterfaceSize, defaults.InterfaceFont, defaults.InterfaceSize,
                fonts, Enumerable.Range(11, 6).Select(i => (double)i),
                (name, size) => Typography = Typography with { InterfaceFont = name, InterfaceSize = (int)size }),
            new("Commands and scripts", "LINE 0,0 100,50", "Text size",
                Typography.CommandFont, Typography.CommandSize, defaults.CommandFont, defaults.CommandSize,
                fonts, Enumerable.Range(10, 15).Select(i => (double)i),
                (name, size) => Typography = Typography with { CommandFont = name, CommandSize = (int)size }),
            new("New drawings", "A   4 × Ø10   90° ±0.5°", "Label height (mm)",
                Typography.Drawing.Family, Typography.Drawing.LabelHeightMm,
                defaults.Drawing.Family, defaults.Drawing.LabelHeightMm,
                fonts, [1, 1.8, 2.5, 3, 3.5, 5, 7, 10, 14, 20, 25],
                (name, size) => Typography = Typography with { Drawing = new(name, size) }, drawing: true)
        ];
    }
}
