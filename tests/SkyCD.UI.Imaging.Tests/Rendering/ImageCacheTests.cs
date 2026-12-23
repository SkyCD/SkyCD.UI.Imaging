using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Xunit;

namespace SkyCD.Imaging.Tests.Rendering;

public sealed class ImageCacheTests
{
    [Fact]
    public void ValueCacheHonorsEqualityAndClear()
    {
        var cache = new ImageCache<string>(StringComparer.OrdinalIgnoreCase);
        var image = new TestImage();
        Assert.Same(image, cache.GetOrLoad("PDF", _ => image));
        Assert.Same(image, cache.GetOrLoad("pdf", _ => throw new InvalidOperationException()));
        Assert.Null(cache.GetOrLoad("missing", _ => null));
        Assert.Null(cache.GetOrLoad("MISSING", _ => throw new InvalidOperationException()));

        cache.Clear();
        Assert.NotSame(image, cache.GetOrLoad("pdf", _ => new TestImage()));
        Assert.NotNull(cache.GetOrLoad("missing", _ => new TestImage()));
    }

    [Fact]
    public void CompositeKeysCacheEachCombinationAndLoadOnceConcurrently()
    {
        var cache = new ImageCache<(string Extension, int Size)>();
        var loads = 0;
        var image = new TestImage();
        Parallel.For(0, 20, _ => Assert.Same(image, cache.GetOrLoad(("pdf", 16), _ =>
        {
            Interlocked.Increment(ref loads);
            return image;
        })));
        Assert.Equal(1, loads);
        Assert.NotSame(image, cache.GetOrLoad(("pdf", 32), _ => new TestImage()));
    }

    [Fact]
    public void WeakCacheDistinguishesSourcesAndRenderingParameters()
    {
        var cache = new WeakImageCache<byte[], (int Size, Color Color)>();
        byte[] source = [1];
        var parameters = (16, Colors.Black);
        var image = new TestImage();
        Assert.Same(image, cache.GetOrLoad(source, parameters, (bytes, variant) =>
        {
            Assert.Same(source, bytes);
            Assert.Equal(parameters, variant);
            return image;
        }));
        Assert.Same(image, cache.GetOrLoad(source, parameters, (_, _) => throw new InvalidOperationException()));
        Assert.NotSame(image, cache.GetOrLoad([1], parameters, (_, _) => new TestImage()));
        Assert.NotSame(image, cache.GetOrLoad(source, (32, Colors.Black), (_, _) => new TestImage()));
        Assert.NotSame(image, cache.GetOrLoad(source, (16, Colors.White), (_, _) => new TestImage()));
    }

    private sealed class TestImage : IImage
    {
        public Size Size => new(16, 16);
        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) { }
    }
}
