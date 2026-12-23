using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Svg.Skia;
using SkyCD.Imaging.Rendering;
using SkyCD.Media.Imaging.Conversion;
using SkyCD.Media.Imaging.Rendering;
using ImageConvert = SkyCD.Media.Imaging.Conversion.Convert;

namespace SkyCD.Imaging;

/// <summary>
/// Loads artwork as Avalonia images. Simple SVG shapes use solid-filled geometry
/// and other SVG artwork uses the SVG renderer. Both preserve the artwork's original colors.
/// </summary>
public static class ArtworkRenderer
{
    private static readonly ConcurrentDictionary<(string Source, string Name), Lazy<IImage>> Images = new();

    /// <summary>Shares an image for a stable source and name. Include the variant in the name when it affects rendering.</summary>
    public static IImage GetOrLoad(string source, string name, Func<IImage> load) =>
        Images.GetOrAdd((source, name), static (_, loader) => new(loader), load).Value;

    /// <summary>Loads an SVG document from a stream. The caller owns the stream.</summary>
    public static IImage LoadSvg(Stream stream)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        return LoadSvg(reader.ReadToEnd());
    }

    /// <summary>Loads an encoded SVG document, including declarations and leading XML comments.</summary>
    public static IImage LoadSvg(ReadOnlyMemory<byte> data)
    {
        using var stream = OpenRead(data);
        return LoadSvg(stream);
    }

    /// <summary>Loads an SVG document, using flat geometry when it preserves the SVG's appearance.</summary>
    public static IImage LoadSvg(string svg)
    {
        var root = XElement.Parse(svg);
        return (IImage?)SvgGeometryRenderer.TryCreate(root, useViewBoxSize: false)
            ?? new SvgImage { Source = SvgSource.LoadFromSvg(svg) };
    }

    /// <summary>Rasterizes encoded SVG artwork to a bitmap of the requested dimensions, preserving aspect ratio.</summary>
    public static Bitmap? RasterizeSvg(ReadOnlyMemory<byte> data, int width, int height)
    {
        using var stream = OpenRead(data);
        return RasterizeSvg(stream, width, height);
    }

    /// <summary>Rasterizes SVG artwork to a bitmap. The caller owns the stream and returned bitmap.</summary>
    public static Bitmap? RasterizeSvg(Stream stream, int width, int height) =>
        SvgRasterizer.Render(stream, width, height, ImageFormat.Png) is { } encoded
            ? BitmapLoader.TryLoadBytes(encoded)
            : null;

    /// <summary>
    /// Renders solid SVG shapes in viewBox coordinates and substitutes the supplied currentColor.
    /// Returns null for invalid or unsupported artwork. The caller owns the stream.
    /// </summary>
    public static DrawingImage? TryLoadFlatSvg(Stream stream, Color? currentColor = null)
    {
        try
        {
            var root = XElement.Load(stream);
            return SvgGeometryRenderer.TryCreate(root, useViewBoxSize: true, currentColor);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>Decodes bitmap or UTF-8 SVG artwork. Returns null for missing or unreadable image data.</summary>
    public static IImage? DecodeArtwork(byte[]? encodedImage)
    {
        return encodedImage is null ? null : DecodeArtwork((ReadOnlyMemory<byte>)encodedImage);
    }

    /// <summary>
    /// Decodes raster (including TIFF) or SVG artwork. An optional converter can normalize additional
    /// raster encodings into a supported format. The requested width applies only to bitmaps.
    /// </summary>
    public static IImage? DecodeArtwork(ReadOnlyMemory<byte> encodedImage, int? pixelWidth = null,
        Func<ReadOnlyMemory<byte>, byte[]?>? convertRaster = null)
    {
        if (encodedImage.IsEmpty)
        {
            return null;
        }

        if (BitmapLoader.TryLoadBytes(encodedImage, pixelWidth) is { } bitmap)
        {
            return bitmap;
        }

        var svg = Encoding.UTF8.GetString(encodedImage.Span).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        if (!svg.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) &&
            !svg.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) &&
            !svg.StartsWith("<!--", StringComparison.Ordinal))
        {
            var converted = convertRaster?.Invoke(encodedImage)
                ?? ImageConvert.TryConvert(encodedImage, ImageFormat.Tiff, ImageFormat.Png);
            return converted is not null ? BitmapLoader.TryLoadBytes(converted, pixelWidth) : null;
        }

        try
        {
            if (XElement.Parse(svg).Name.LocalName != "svg")
            {
                return null;
            }

            return LoadSvg(svg);
        }
        catch (Exception exception) when (exception is XmlException or ArgumentException or FormatException or
            InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Decodes a bitmap from a stream. The caller owns the bitmap and the stream.</summary>
    public static Bitmap LoadBitmap(Stream stream) => LoadBitmap(stream, null);

    /// <summary>Decodes encoded bitmap bytes, optionally at the requested width.</summary>
    public static Bitmap LoadBitmap(ReadOnlyMemory<byte> data, int? pixelWidth = null)
    {
        using var stream = OpenRead(data);
        return LoadBitmap(stream, pixelWidth);
    }

    /// <summary>Decodes a bitmap, optionally at a specified width, preserving its aspect ratio.</summary>
    public static Bitmap LoadBitmap(Stream stream, int? pixelWidth)
    {
        if (pixelWidth is { } width)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        }

        var bitmap = pixelWidth is { } decodeWidth
            ? Bitmap.DecodeToWidth(stream, decodeWidth)
            : new Bitmap(stream);
        if (bitmap.PixelSize.Width > 0 && bitmap.PixelSize.Height > 0)
        {
            return bitmap;
        }

        bitmap.Dispose();
        throw new InvalidDataException("The decoded bitmap has no pixels.");
    }
    private static MemoryStream OpenRead(ReadOnlyMemory<byte> data) =>
        MemoryMarshal.TryGetArray(data, out var segment) && segment.Array is { } array
            ? new MemoryStream(array, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(data.ToArray(), writable: false);

}
