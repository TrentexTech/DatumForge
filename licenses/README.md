# License sources

These files are embedded in DatumForge for offline reading. The application uses the [root MIT license](../LICENSE). Third-party works retain their respective terms. Text snapshots use UTF-8 and normalized line endings and trailing whitespace.

## Upstream files

- [Inter](https://github.com/rsms/inter/blob/0a5106e0b/LICENSE.txt)
- [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono/blob/v2.304/OFL.txt)
- [Avalonia](https://github.com/AvaloniaUI/Avalonia/blob/2d79ba55fae1b1e71c69f93a668080c9029e6a31/licence.md)
- [Mcp](https://github.com/modelcontextprotocol/csharp-sdk/blob/4e4544d127659e0966aeaa404c12932cc0e1572f/LICENSE)
- [Tmds](https://github.com/tmds/Tmds.DBus/blob/b4a7fed0b878f74cb54f7cca84d2889af4e596ba/COPYING)
- [RecyclableMemoryStream](https://github.com/microsoft/Microsoft.IO.RecyclableMemoryStream/blob/e29a28387da9018fa9605a1dcb3f7a0435aa9974/LICENSE)
- [Extensions](https://github.com/dotnet/extensions/blob/ec513f282588f3913b27da41b51bca01c333b3a7/LICENSE)
- [MicroCom](https://github.com/kekekeks/MicroCom/blob/76785efcafd91b5902fd19dd11145f6dd655b7b4/LICENSE)

Inter 3.019 is the typeface inside Avalonia.Fonts.Inter 12.1.4. The font has its own license. The MCP file includes the upstream project's licensing transition notice and both software licenses.

[JetBrains Mono Regular](../src/DatumForge.App/Assets/Fonts/JetBrainsMono-Regular.ttf) is the unmodified [v2.304 TrueType file](https://github.com/JetBrains/JetBrainsMono/blob/v2.304/fonts/ttf/JetBrainsMono-Regular.ttf) used for commands and drawing scripts. Its SHA-256 is `a0bf60ef0f83c5ed4d7a75d45838548b1f6873372dfac88f71804491898d138f`.

[osifont](../third-party/osifont/) includes the unmodified [LGPL build and FontForge source](https://github.com/hikikomori82/osifont/tree/2e9aa86a8a09b044e08c00f5a4a2505dc3ca9f6e) and the upstream generation script with a trailing blank line removed. The SHA-256 of `osifont-lgpl3fe.ttf` is `81880ba0a1ba2e15752f5ec536f227a69bec98b73ae8200780804b66750320b6`. [Osifont.txt](Osifont.txt) includes the font's notice and exception followed by [the LGPL and GPL texts](https://github.com/spdx/license-list-data/blob/main/text/LGPL-3.0-only.txt). Distribute the whole `Fonts` directory with the executable so users can rebuild or replace the typeface.

## NuGet files

Paths below start in the NuGet global packages directory.

- `PDFsharp.txt` uses the MIT expression and copyright from `pdfsharp/6.2.4/pdfsharp.nuspec`. The core package assembles optional layers from locally generated vector pages. Keep the MIT release pinned when updating.
- PDFsharp's transitive `System.Security.Cryptography.Pkcs` dependency is pinned directly to 10.0.16. Its notices match `DotNet-notices.txt` after line ending normalization.
- `Drawing-notices.txt` comes from `system.drawing.common/10.0.16/THIRD-PARTY-NOTICES.TXT`. Its license matches `DotNet.txt`. The transitive Microsoft.Win32.SystemEvents 10.0.16 notices match `DotNet-notices.txt`.

- `Angle.txt` from `avalonia.angle.windows.natives/2.1.27548.20260419/LICENSE`
- `CommunityToolkit.txt` from `communitytoolkit.mvvm/8.4.2/License.md`
- `CommunityToolkit-notices.txt` from `communitytoolkit.mvvm/8.4.2/ThirdPartyNotices.txt`
- `SkiaSharp.txt` from `skiasharp/3.119.4/LICENSE.txt`
- `SkiaSharp-notices.txt` from `skiasharp.nativeassets.win32/3.119.4/THIRD-PARTY-NOTICES.txt`
- `DotNet.txt` from `microsoft.netcore.app.runtime.win-x64/10.0.16/LICENSE.TXT`
- `DotNet-notices.txt` from `microsoft.netcore.app.runtime.win-x64/10.0.16/THIRD-PARTY-NOTICES.TXT`
- `RuntimeLibraries-notices.txt` from `microsoft.extensions.logging.abstractions/11.0.1/THIRD-PARTY-NOTICES.TXT`

HarfBuzzSharp 8.3.1.3 and SkiaSharp 3.119.4 have identical license and native notices files. The dependency injection, logging and diagnostic source packages at 11.0.1 also share one notices file. The .NET runtime files are from the Windows self-contained runtime pack. The running patch version can differ.

## Maintenance

When changing dependencies, compare the application's Release dependency manifest and bundled assets with [the catalog](../src/DatumForge.App/ViewModels/LicenseEntry.cs). Refresh the relevant snapshots from the matching upstream revision or package, check included notices, and update this list. Include fonts separately from their packaging libraries. Keep the vendor notice for the developer tools bridge separate from Avalonia's MIT license.
