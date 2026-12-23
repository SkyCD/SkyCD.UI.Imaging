using System;
using System.IO;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System.Threading;
using System.Threading.Tasks;

namespace SkyCD.Imaging;

public static class BitmapLoader
{
    /// <summary>Checks for a base64 or image data URI prefix.</summary>
    public static bool HasEmbeddedDataPrefix(string? data) =>
        data is not null && (data.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) ||
            data.StartsWith("base64:", StringComparison.OrdinalIgnoreCase));

    /// <summary>Loads a bitmap from a file, or returns null when it cannot be read or decoded.</summary>
    public static Bitmap? TryLoadFile(string? path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            return ArtworkRenderer.LoadBitmap(stream);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            ArgumentException or FormatException or NotSupportedException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Loads a bitmap from an Avalonia asset URI. The caller owns the bitmap.</summary>
    public static Bitmap LoadResource(Uri uri)
    {
        using var stream = AssetLoader.Open(uri);
        return ArtworkRenderer.LoadBitmap(stream);
    }

    /// <summary>Decodes a bitmap outside the calling thread. Cancellation can prevent a queued decode.</summary>
    public static Task<Bitmap> LoadBytesAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
        Task.Run(() => ArtworkRenderer.LoadBitmap(data), cancellationToken);

    /// <summary>Decodes base64 bitmap data, including base64-prefixed strings and image data URIs.</summary>
    public static Bitmap? TryLoadEmbedded(string? data)
    {
        if (string.IsNullOrWhiteSpace(data))
        {
            return null;
        }

        var payload = data.Trim();
        if (payload.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            var separator = payload.IndexOf(',');
            if (separator < 0)
            {
                return null;
            }

            payload = payload[(separator + 1)..].Trim();
        }
        else if (payload.StartsWith("base64:", StringComparison.OrdinalIgnoreCase))
        {
            payload = payload["base64:".Length..].Trim();
        }

        if (payload.Length == 0)
        {
            return null;
        }

        try
        {
            return TryLoadBytes(Convert.FromBase64String(payload));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Decodes supplied bitmap bytes or returns null for missing or invalid data.</summary>
    public static Bitmap? TryLoadBytes(byte[]? encodedImage) =>
        encodedImage is null ? null : TryLoadBytes((ReadOnlyMemory<byte>)encodedImage);

    /// <summary>Decodes a bitmap, optionally at a specified width, preserving its aspect ratio.</summary>
    public static Bitmap? TryLoadBytes(ReadOnlyMemory<byte> encodedImage, int? pixelWidth = null)
    {
        if (encodedImage.IsEmpty)
        {
            return null;
        }

        try
        {
            return ArtworkRenderer.LoadBitmap(encodedImage, pixelWidth);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or
            NotSupportedException or InvalidDataException)
        {
            return null;
        }
    }
}
