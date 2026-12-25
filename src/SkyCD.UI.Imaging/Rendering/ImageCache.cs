using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Media;

namespace SkyCD.Imaging;

/// <summary>Shares lazily loaded images using value-based keys, including composite keys.</summary>
public sealed class ImageCache<TKey> where TKey : notnull
{
    private readonly IEqualityComparer<TKey>? comparer;
    private ConcurrentDictionary<TKey, Lazy<IImage?>> images;

    public ImageCache(IEqualityComparer<TKey>? comparer = null)
    {
        this.comparer = comparer;
        images = new(comparer);
    }

    /// <summary>Loads an image once per key, including null results.</summary>
    public IImage? GetOrLoad(TKey key, Func<TKey, IImage?> load) =>
        Volatile.Read(ref images).GetOrAdd(key, static (cacheKey, loader) => new(() => loader(cacheKey)), load).Value;

    /// <summary>Releases cached references. Lookups already in progress cannot repopulate the new cache.</summary>
    public void Clear() => Interlocked.Exchange(ref images, new(comparer));
}
