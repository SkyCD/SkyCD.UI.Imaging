using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia.Media;

namespace SkyCD.Imaging;

/// <summary>Shares images by source reference and value-based rendering parameters without retaining their sources.</summary>
public sealed class WeakImageCache<TKey, TParameters>
    where TKey : class
    where TParameters : notnull
{
    private readonly IEqualityComparer<TParameters>? comparer;
    private readonly ConditionalWeakTable<TKey, ImageCache<TParameters>> images = new();

    public WeakImageCache(IEqualityComparer<TParameters>? comparer = null) => this.comparer = comparer;

    /// <summary>Loads and shares an image for a source and parameter combination while the source remains alive.</summary>
    public IImage? GetOrLoad(TKey source, TParameters parameters, Func<TKey, TParameters, IImage?> load) =>
        images.GetValue(source, _ => new(comparer)).GetOrLoad(parameters, variant => load(source, variant));
}
