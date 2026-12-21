using Avalonia;

namespace SkyCD.Imaging;

/// <summary>Estimates uncompressed bitmap storage.</summary>
public static class BitmapMemory
{
    /// <summary>Estimates the byte count for a 32-bit bitmap, excluding object and row-alignment overhead.</summary>
    public static long EstimateBgra32Bytes(PixelSize size) => (long)size.Width * size.Height * 4;
}
