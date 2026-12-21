using System;
using System.IO;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Svg.Skia;
using SkyCD.Imaging.Tests.Fixtures;
using Xunit;

namespace SkyCD.Imaging.Tests.Rendering;

[Collection(nameof(AvaloniaRenderingFixture))]
public sealed class ArtworkRendererTests
{
    [Fact]
    public void FlatArtworkPreservesCanvasAndPaintOrder()
    {
        var image = Assert.IsType<DrawingImage>(ArtworkRenderer.LoadSvg(Document("""
            <path fill="#123456" d="M1 1h6v6z"/>
            <circle fill="#5dadec" cx="18" cy="18" r="9"/>
            <ellipse fill="#dd2e44" cx="10" cy="20" rx="4" ry="6"/>
            """)));
        var drawing = Assert.IsType<DrawingGroup>(image.Drawing);

        Assert.Equal(new Size(36, 40), image.Size);
        Assert.Collection(drawing.Children,
            layer => AssertFill(layer, Colors.Transparent),
            layer => AssertFill(layer, Color.Parse("#123456")),
            layer => AssertFill(layer, Color.Parse("#5dadec")),
            layer => AssertFill(layer, Color.Parse("#dd2e44")));
    }

    [Theory]
    [InlineData("""<g><path fill="#5dadec" d="M1 1h6v6z"/></g>""")]
    [InlineData("""<path fill="#5dadec" stroke="#dd2e44" d="M1 1h6v6z"/>""")]
    [InlineData("""<circle fill="#5dadec" cx="9" cy="9" r="4" transform="translate(2 2)"/>""")]
    [InlineData("""<rect fill="#5dadec" width="6" height="6"/>""")]
    public void ComplexArtworkUsesSvgFallback(string body)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Document(body)));

        var image = Assert.IsType<SvgImage>(ArtworkRenderer.LoadSvg(stream));

        Assert.NotNull(image.Source);
        Assert.Equal(new Size(36, 40), image.Size);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void FlatSvgUsesViewBoxAndInheritsColorAndFillRule()
    {
        var svg = """
            <svg xmlns="http://www.w3.org/2000/svg" width="1em" height="1em"
                 style="flex:none;line-height:1" viewBox="0 0 24 24" fill="currentColor" fill-rule="evenodd">
              <title>Example</title>
              <path d="M1 1h12v12H1z M4 4h6v6H4z" clip-rule="evenodd"/>
              <path d="M19 19h2v2h-2z" fill="#123456"/>
            </svg>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));

        var image = ArtworkRenderer.TryLoadFlatSvg(stream, Colors.White);

        Assert.NotNull(image);
        var drawing = Assert.IsType<DrawingGroup>(image.Drawing);
        Assert.Equal(new Size(24, 24), image.Size);
        Assert.Equal(3, drawing.Children.Count);
        AssertFill(drawing.Children[1], Colors.White);
        AssertFill(drawing.Children[2], Color.Parse("#123456"));
        var layer = Assert.IsType<GeometryDrawing>(drawing.Children[1]);
        Assert.True(layer.Geometry!.FillContains(new Point(2, 2)));
        Assert.False(layer.Geometry.FillContains(new Point(6, 6)));
        Assert.True(stream.CanRead);
    }

    [Theory]
    [InlineData("<svg")]
    [InlineData("""<svg viewBox="0 0 24 24" style="opacity:.5"><path d="M1 1h6v6z" fill="#123456"/></svg>""")]
    [InlineData("""<svg viewBox="0 0 24 24"><path d="M1 1h6v6z" fill="currentColor"/></svg>""")]
    public void FlatSvgReturnsNullWhenItCannotPreserveAppearance(string svg)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));

        Assert.Null(ArtworkRenderer.TryLoadFlatSvg(stream));
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void CacheDistinguishesCollectionsWithTheSameAssetName()
    {
        const string name = "shared-name";
        const string body = """<path fill="#5dadec" d="M1 1h6v6z"/>""";
        var first = ArtworkRenderer.GetOrLoad("one", name, () => ArtworkRenderer.LoadSvg(Document(body)));
        var second = ArtworkRenderer.GetOrLoad("two", name, () => ArtworkRenderer.LoadSvg(Document(body)));

        Assert.NotSame(first, second);
        Assert.Same(first, ArtworkRenderer.GetOrLoad("one", name, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void LoadsBitmapAndLeavesStreamOpen()
    {
        using var stream = new MemoryStream(Convert.FromBase64String(TestImages.PngBase64));
        using var bitmap = ArtworkRenderer.LoadBitmap(stream);

        Assert.Equal(new PixelSize(1, 1), bitmap.PixelSize);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void DecodesBitmapArtwork()
    {
        using var bitmap = Assert.IsType<Avalonia.Media.Imaging.Bitmap>(
            ArtworkRenderer.DecodeArtwork(Convert.FromBase64String(TestImages.PngBase64)));
        Assert.Equal(new PixelSize(1, 1), bitmap.PixelSize);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\uFEFF")]
    [InlineData("<?xml version=\"1.0\"?>")]
    public void DecodesSvgArtwork(string prefix)
    {
        var image = ArtworkRenderer.DecodeArtwork(Encoding.UTF8.GetBytes(prefix +
            Document("""<circle fill="#123456" cx="18" cy="18" r="9"/>""")));
        Assert.IsType<DrawingImage>(image);
        Assert.Equal(new Size(36, 40), image.Size);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not artwork")]
    [InlineData("<svg")]
    [InlineData("<?xml version=\"1.0\"?><root/>")]
    public void InvalidArtworkReturnsNull(string input)
    {
        Assert.Null(ArtworkRenderer.DecodeArtwork(input is null ? null : Encoding.UTF8.GetBytes(input)));
    }

    private static string Document(string body) =>
        $"""<svg xmlns="http://www.w3.org/2000/svg" width="36" height="40" viewBox="0 0 36 40">{body}</svg>""";

    private static void AssertFill(Drawing layer, Color color)
    {
        var geometry = Assert.IsType<GeometryDrawing>(layer);
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(geometry.Brush);
        Assert.Equal(color, brush.Color);
    }
}
