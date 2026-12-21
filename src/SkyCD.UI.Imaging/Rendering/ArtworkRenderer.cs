using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Svg.Skia;
using SkyCD.Imaging.Rendering;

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

    /// <summary>Loads an SVG document, using flat geometry when it preserves the SVG's appearance.</summary>
    public static IImage LoadSvg(string svg)
    {
        var root = XElement.Parse(svg);
        return (IImage?)SvgGeometryRenderer.TryCreate(root, useViewBoxSize: false)
            ?? new SvgImage { Source = SvgSource.LoadFromSvg(svg) };
    }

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
        if (encodedImage is not { Length: > 0 })
        {
            return null;
        }

        if (BitmapLoader.TryLoadBytes(encodedImage) is { } bitmap)
        {
            return bitmap;
        }

        var svg = Encoding.UTF8.GetString(encodedImage).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        if (!svg.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) &&
            !svg.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
        {
            return null;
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
    public static Bitmap LoadBitmap(Stream stream)
    {
        var bitmap = new Bitmap(stream);
        if (bitmap.PixelSize.Width > 0 && bitmap.PixelSize.Height > 0)
        {
            return bitmap;
        }

        bitmap.Dispose();
        throw new InvalidDataException("The decoded bitmap has no pixels.");
    }
}
