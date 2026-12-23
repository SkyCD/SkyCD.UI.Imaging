using Avalonia.Media;

namespace SkyCD.Imaging;

/// <summary>Creates vector images from Avalonia geometries or SVG-style path strings.</summary>
public static class GeometryImageRenderer
{
    public static DrawingImage Create(Geometry geometry, IBrush brush)
    {
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing { Geometry = geometry, Brush = brush });
        return new DrawingImage { Drawing = drawing };
    }

    public static DrawingImage Create(string pathData, IBrush brush) =>
        Create(StreamGeometry.Parse(pathData), brush);
}
