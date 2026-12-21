using System;
using System.Runtime.CompilerServices;
using Avalonia.Media;

namespace SkyCD.Imaging;

/// <summary>Shares lazily loaded images by reference identity without keeping their source keys alive.</summary>
public sealed class WeakImageCache<TKey> where TKey : class
{
    private readonly ConditionalWeakTable<TKey, Lazy<IImage?>> images = new();

    /// <summary>Returns the shared image for a source, loading it once while the source remains alive.</summary>
    public IImage? GetOrLoad(TKey source, Func<TKey, IImage?> load) =>
        images.GetValue(source, key => new Lazy<IImage?>(() => load(key))).Value;
}
