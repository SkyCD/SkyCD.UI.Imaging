[![License](https://img.shields.io/github/license/SkyCD/SkyCD.UI.Imaging?style=flat-square&label=license&color=blue&logo=opensourceinitiative&logoColor=white)](https://github.com/SkyCD/SkyCD.UI.Imaging/blob/main/LICENSE)
[![Release](https://img.shields.io/github/v/tag/SkyCD/SkyCD.UI.Imaging?style=flat-square&sort=semver&logo=github&logoColor=white&label=release&color=brightgreen)](https://github.com/SkyCD/SkyCD.UI.Imaging/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/SkyCD/SkyCD.UI.Imaging/ci.yml?style=flat-square&branch=main&logo=github&logoColor=white&label=build)](https://github.com/SkyCD/SkyCD.UI.Imaging/actions/workflows/ci.yml?branch=main)
[![NuGet downloads](https://img.shields.io/nuget/dt/SkyCD.UI.Imaging?style=flat-square&logo=nuget&logoColor=white&label=NuGet%20downloads)](https://www.nuget.org/packages/SkyCD.UI.Imaging)
[![.NET](https://img.shields.io/badge/dynamic/xml?url=https%3A%2F%2Fraw.githubusercontent.com%2FSkyCD%2FSkyCD.UI.Imaging%2Fmain%2Fsrc%2FSkyCD.UI.Imaging%2FSkyCD.UI.Imaging.csproj&query=%2F%2FTargetFramework%5B1%5D&label=.NET&color=512BD4&logo=dotnet&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/core/versions/)

# SkyCD.UI.Imaging

SkyCD.UI.Imaging is what lets an [Avalonia](https://github.com/AvaloniaUI/Avalonia) desktop program draw pictures. It reads SVG icons, the vector artwork that stays sharp at any size and can be recolored to match the theme, and ordinary encoded pictures such as PNG or JPEG, then hands both to the window as an image a control can display. Artwork that arrives as markup, as embedded data, or as a file goes through one loader, so it draws the same way everywhere in the program.

## Why this library?

- The two ways of drawing an SVG sit behind one method. LoadSvg draws a document as Avalonia geometry whenever the flat renderer can reproduce it, which needs solid-filled path, circle or ellipse children and nothing on the root element beyond size, viewBox and fill attributes, and hands anything else (a group, a stroke, a transform, a rect) to the [Svg.Skia](https://github.com/wieslawsoltes/Svg.Skia) renderer, so an icon set does not have to be sorted or tagged first.
- Artwork arrives as markup, as a data: URI, as a base64: prefixed string, or as encoded bytes, and each form is unwrapped and decoded here. TryLoadFlatSvg, TryLoadEmbedded and BitmapBytesConverter.Decode answer null for artwork that cannot be used: SVG the flat renderer cannot draw, a blank or malformed embedded string, and bytes that decode to an image with no pixels.
- GetOrLoad keeps one shared image per source and name and builds it once even when several callers ask at the same time, so that cache is not written again in every view model.

## Installation

### From NuGet.org

```sh
dotnet add package SkyCD.UI.Imaging --version 0.2.0
```

The package is published through NuGet.org Trusted Publishing.

### From source

The repository needs the current .NET SDK and has no submodules or native build step. The library project has no reference to an application or to a plugin SDK, and its only package references are [Avalonia](https://github.com/AvaloniaUI/Avalonia), [Avalonia.Skia](https://github.com/AvaloniaUI/Avalonia/tree/main/src/Skia/Avalonia.Skia) and [Svg.Controls.Skia.Avalonia](https://github.com/wieslawsoltes/Svg.Skia).

```sh
git clone https://github.com/SkyCD/SkyCD.UI.Imaging
cd SkyCD.UI.Imaging
dotnet restore SkyCD.UI.Imaging.slnx --locked-mode
dotnet pack src/SkyCD.UI.Imaging/SkyCD.UI.Imaging.csproj -c Release -o artifacts
dotnet nuget add source "$PWD/artifacts" --name skycd-local
```

## Usage

Import SkyCD.Imaging, then load artwork as an IImage or a Bitmap.

```csharp
using Avalonia.Media;
using SkyCD.Imaging;

IImage artwork = ArtworkRenderer.LoadSvg(svgMarkup);      // a string or a Stream overload

IImage icon = ArtworkRenderer.GetOrLoad("lobe", "figma", // one shared image per key
    () => ArtworkRenderer.LoadSvg(svgMarkup));
```

Draw a single-colour SVG flat with a tint:

```csharp
using System.IO;
using Avalonia.Media;
using SkyCD.Imaging;

using var stream = File.OpenRead("checkmark.svg");
DrawingImage? tinted = ArtworkRenderer.TryLoadFlatSvg(stream, currentColor: Colors.White);
```

Decode embedded bitmap data:

```csharp
using System.Globalization;
using Avalonia.Media.Imaging;
using SkyCD.Imaging;
using SkyCD.Imaging.Converters;

using var fromText = BitmapLoader.TryLoadEmbedded(embeddedData);  // data: URI or base64: prefix
using var fromBytes = BitmapBytesConverter.Decode(encodedBytes);  // encoded PNG or JPEG bytes

var converter = new BitmapBytesConverter();                       // one-way IValueConverter
object? bitmap = converter.Convert(encodedBytes, typeof(Bitmap), null, CultureInfo.InvariantCulture);
```

- The caller owns every stream and every Bitmap: LoadSvg and LoadBitmap leave a supplied stream open, and a returned bitmap has to be disposed.
- LoadBitmap reports a decode that produced no pixels as InvalidDataException after disposing the bitmap, and TryLoadEmbedded and BitmapBytesConverter.Decode catch that and answer null.
- LoadSvg throws XmlException for markup that is not valid XML.
- TryLoadFlatSvg renders in viewBox coordinates, uses its tint argument for currentColor fills, and returns null when an SVG cannot be drawn flat: a rect or g element, a stroke, a transform, or a currentColor fill with no tint supplied.
- GetOrLoad is thread-safe, runs its loader once per key, never evicts and hands out shared images, so a key has to include any size or theme variant.
- BitmapBytesConverter is one-way: ConvertBack throws NotSupportedException, Convert returns null for a value that is not a byte array, and the culture argument is not read.
- Everything needs an Avalonia application using the Skia backend, and none of the methods are asynchronous or take a cancellation token.

### Loading and sharing other image sources

```csharp
using Avalonia.Media;
using SkyCD.Imaging;

using var bitmap = BitmapLoader.TryLoadFile("picture.png");
using var resource = BitmapLoader.LoadResource(new Uri("avares://MyApp/Assets/icon.png"));
using var asyncBitmap = await BitmapLoader.LoadBytesAsync(encodedBytes, cancellationToken);
IImage? artwork = ArtworkRenderer.DecodeArtwork(encodedBytes.AsMemory(), pixelWidth: 32);
using var rasterized = ArtworkRenderer.RasterizeSvg(svgBytes, width: 32, height: 32);
DrawingImage path = GeometryImageRenderer.Create("M0 0 L12 0 L12 12 Z", Brushes.Red);

var cache = new WeakImageCache<byte[]>();
IImage? sharedImage = cache.GetOrLoad(encodedBytes, bytes => ArtworkRenderer.DecodeArtwork(bytes));
```

The width applies to raster images and preserves aspect ratio. DecodeArtwork handles TIFF using SkyCD.Media.Imaging and accepts an optional conversion callback for additional encodings. RasterizeSvg creates a bitmap at the specified dimensions with centered, aspect-ratio-preserving artwork. Cached images are shared and the cache uses reference identity without keeping source keys alive. The caller owns individually loaded bitmaps. `BitmapMemory.EstimateBgra32Bytes` estimates the uncompressed pixel storage for a 32-bit bitmap.


For shared artwork whose identity is a value or a combination of values, use `ImageCache<TKey>`. It supports a custom equality comparer, caches missing images, and can be cleared when associations change. Use `WeakImageCache<TKey, TParameters>` when artwork belongs to a source object that must remain collectible, for example encoded image bytes with a requested size or theme color.

```csharp
var bySize = new ImageCache<(string Name, int Size)>();
var bySource = new WeakImageCache<byte[], int>();
IImage? icon = bySource.GetOrLoad(encodedBytes, 32, (bytes, width) =>
    ArtworkRenderer.DecodeArtwork(bytes, pixelWidth: width));
```

Use `BoundedAsyncImageCache<TKey>` when loading thumbnails or previews asynchronously. It coalesces requests, measures decoded bitmaps, and evicts least-recently-used images to stay within entry and memory budgets.

## Testing & Quality

CI runs these steps in this order (.github/workflows/ci.yml, display name "Imaging package"):

```sh
dotnet restore SkyCD.UI.Imaging.slnx --locked-mode
dotnet format SkyCD.UI.Imaging.slnx --verify-no-changes --no-restore --verbosity minimal
dotnet test SkyCD.UI.Imaging.slnx -c Release --no-restore
dotnet pack src/SkyCD.UI.Imaging/SkyCD.UI.Imaging.csproj -c Release --no-restore -o artifacts
```

The workflow runs on Linux, Windows and macOS ARM64 on pull requests and on pushes to main and to v\* tags, after actions/setup-dotnet@v6 installs the .NET SDK version the workflow pins; the repository has no global.json. The workflow never runs dotnet build, because dotnet test builds first; dotnet build SkyCD.UI.Imaging.slnx -c Release on its own is also fine. Tests use xUnit (xunit 2.9.3, Microsoft.NET.Test.Sdk 18.11.0) in tests/SkyCD.UI.Imaging.Tests and cover 11 test methods, 7 \[Fact\] and 4 \[Theory\]. Each test class carries \[Collection(nameof(AvaloniaRenderingFixture))\], and that fixture builds an AppBuilder with UseStandardRuntimePlatformSubsystem() and UseSkia() and calls the initializers directly, so the suite needs no Avalonia.Headless package but does need Skia's native assets at run time. There is no Directory.Build.props, so no shared TreatWarningsAsErrors or analyzer setting applies; Nullable is enabled in the library project, and RestorePackagesWithLockFile is set in both project files, which is why each commits a packages.lock.json for the --locked-mode restore above. Two further gates run on a tag: the tag name must equal v$(dotnet msbuild src/SkyCD.UI.Imaging/SkyCD.UI.Imaging.csproj -getProperty:PackageVersion), and the publish job then pushes artifacts/\*.nupkg to https://api.nuget.org/v3/index.json with --skip-duplicate. The workflow has no SBOM or vulnerability scan step.

## Contributing

- Report a bug at https://github.com/SkyCD/SkyCD.UI.Imaging/issues/new with the package version, the operating system, and a minimal repro. For app-level symptoms, open the issue in the host repository https://github.com/SkyCD/SkyCD/issues instead.
- To fix something, open an issue first when none covers it, then branch from main as \<issue\>-\<short-slug\> and keep one issue per branch.
- Commit messages begin with the issue number in brackets, for example \[9\] Share SVG tinting and validated bitmap loading.
- Pull requests target main, start with Fixes #\<issue-number\>: \<issue title\>, and list the commands from ## Testing \& Quality that you ran.
- Run dotnet format SkyCD.UI.Imaging.slnx --verify-no-changes before committing.

The packaged .nupkg carries both
README.md and LICENSE.

## Third-party licenses

| Component | Role here | License | Upstream |
| --- | --- | --- | --- |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) | IImage, Bitmap, geometry and the converter base types | MIT | AvaloniaUI/Avalonia |
| [Avalonia.Skia](https://github.com/AvaloniaUI/Avalonia) | the Skia backend the SVG fallback draws through | MIT | AvaloniaUI/Avalonia |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | managed Skia bindings used by Avalonia.Skia | MIT | mono/SkiaSharp |
| [Skia](https://github.com/google/skia) | native raster engine inside libSkiaSharp | BSD-3-Clause | google/skia |
| [HarfBuzz](https://github.com/harfbuzz/harfbuzz) | text shaping compiled into that same native library | Old MIT | harfbuzz/harfbuzz |
| [Svg.Skia](https://github.com/wieslawsoltes/Svg.Skia) | Svg.Controls.Skia.Avalonia and the Svg.\* scene-graph packages | MIT | wieslawsoltes/Svg.Skia |
| [ExCSS](https://github.com/TylerBrinks/ExCSS) | CSS parsing inside the SVG document model | MIT | TylerBrinks/ExCSS |

Avalonia.Skia is MIT, yet not everything it brings in is: the SkiaSharp.NativeAssets.Linux package ships a THIRD-PARTY-NOTICES.txt carrying Google's BSD-style notice for Skia alongside notices for HarfBuzz, FreeType, ICU, expat, libpng, libjpeg-turbo, zlib and the rest of libSkiaSharp. Those same Skia terms are in google/skia at LICENSE, and the HarfBuzz ones in harfbuzz/harfbuzz at COPYING, which is the "Old MIT" license rather than a detected SPDX identifier. MicroCom.Runtime and Avalonia.Remote.Protocol, which arrive through Avalonia, are MIT, and Avalonia records the sources it incorporated in its own NOTICE.md.
