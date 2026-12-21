using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkyCD.Imaging.Tests.Fixtures;
using Xunit;

namespace SkyCD.Imaging.Tests.Rendering;

[Collection(nameof(AvaloniaRenderingFixture))]
public sealed class SharedImageLoadingTests
{
    private static byte[] Png => Convert.FromBase64String(TestImages.PngBase64);

    [Fact]
    public void LoadsBitmapFromBytesAndFile()
    {
        using var bitmap = BitmapLoader.TryLoadBytes(Png);
        Assert.NotNull(bitmap);
        Assert.Equal(new PixelSize(1, 1), bitmap.PixelSize);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, Png);
            using var fromFile = BitmapLoader.TryLoadFile(path);
            Assert.NotNull(fromFile);
            Assert.Equal(bitmap.PixelSize, fromFile.PixelSize);
            File.WriteAllBytes(path, [1, 2, 3]);
            Assert.Null(BitmapLoader.TryLoadFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void LoadsExplicitSvgWithLeadingComment()
    {
        var data = Encoding.UTF8.GetBytes("""
            <!-- generated artwork -->
            <svg xmlns="http://www.w3.org/2000/svg" width="12" height="12" viewBox="0 0 12 12">
              <path d="M0 0h12v12z" fill="#334455"/>
            </svg>
            """);
        var image = ArtworkRenderer.LoadSvg(data.AsMemory());
        Assert.Equal(new Size(12, 12), image.Size);
    }

    [Fact]
    public void DecodesUnsupportedRasterThroughSuppliedConverter()
    {
        byte[] source = [1, 2, 3];
        using var image = Assert.IsType<Bitmap>(ArtworkRenderer.DecodeArtwork(source, 1,
            data => data.Span.SequenceEqual(source) ? Png : null));
        Assert.Equal(new PixelSize(1, 1), image.PixelSize);
    }

    [Fact]
    public async Task LoadsBitmapAsynchronouslyAndHonorsQueuedCancellation()
    {
        using var bitmap = await BitmapLoader.LoadBytesAsync(Png);
        Assert.Equal(new PixelSize(1, 1), bitmap.PixelSize);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            BitmapLoader.LoadBytesAsync(Png, new CancellationToken(canceled: true)));
    }

    [Fact]
    public void SharesImagesByReference()
    {
        var cache = new WeakImageCache<byte[]>();
        var source = Png;
        var first = cache.GetOrLoad(source, data => ArtworkRenderer.DecodeArtwork(data));
        Assert.NotNull(first);
        Assert.Same(first, cache.GetOrLoad(source, _ => throw new InvalidOperationException()));
        Assert.NotSame(first, cache.GetOrLoad(Png, data => ArtworkRenderer.DecodeArtwork(data)));
    }

    [Fact]
    public void RendersPathUsingProvidedBrush()
    {
        var image = GeometryImageRenderer.Create("M0 0 L12 0 L12 12 Z", Brushes.Red);
        var group = Assert.IsType<DrawingGroup>(image.Drawing);
        var drawing = Assert.IsType<GeometryDrawing>(Assert.Single(group.Children));
        Assert.Same(Brushes.Red, drawing.Brush);
        Assert.Equal(48L, BitmapMemory.EstimateBgra32Bytes(new PixelSize(3, 4)));
    }
}
