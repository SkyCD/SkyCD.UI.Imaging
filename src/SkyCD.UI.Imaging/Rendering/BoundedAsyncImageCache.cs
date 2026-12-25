using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace SkyCD.Imaging;

/// <summary>
/// Asynchronous image cache with hard entry and byte budgets, least-recently-used eviction and request
/// coalescing. Concurrent requests for one key share a single load.
/// </summary>
/// <remarks>
/// A caller's cancellation stops that caller from waiting; it does not abort a load other callers are still
/// waiting on. The load itself receives the cache lifetime token and is aborted only on disposal.
/// </remarks>
public sealed class BoundedAsyncImageCache<TKey> : IDisposable where TKey : notnull
{
    private readonly object gate = new();
    private readonly Dictionary<TKey, LinkedListNode<CacheEntry>> index;
    private readonly LinkedList<CacheEntry> recency = new();
    private readonly Dictionary<TKey, Task<IImage?>> pending;
    private readonly Func<IImage, long> measure;
    private readonly int maxEntries;
    private readonly long maxBytes;
    private readonly CancellationTokenSource lifetime = new();
    private readonly CancellationToken lifetimeToken;
    private long totalBytes;
    private bool isDisposed;

    public BoundedAsyncImageCache(int maxEntries, long maxBytes, Func<IImage, long>? measure = null,
        IEqualityComparer<TKey>? comparer = null)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), maxEntries, "The entry budget must be positive.");
        }

        if (maxBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes), maxBytes, "The byte budget must be positive.");
        }

        this.measure = measure ?? (static image => image is Bitmap bitmap ? BitmapMemory.EstimateBgra32Bytes(bitmap.PixelSize) : 0);
        index = new(comparer);
        pending = new(comparer);
        lifetimeToken = lifetime.Token;
        this.maxEntries = maxEntries;
        this.maxBytes = maxBytes;
    }

    /// <summary>Cached values currently held.</summary>
    public int Count
    {
        get
        {
            lock (gate)
            {
                return recency.Count;
            }
        }
    }

    /// <summary>Measured size of the cached values currently held.</summary>
    public long TotalBytes
    {
        get
        {
            lock (gate)
            {
                return totalBytes;
            }
        }
    }

    /// <summary>Loads in flight for the current cache generation.</summary>
    public int PendingCount
    {
        get
        {
            lock (gate)
            {
                return pending.Count;
            }
        }
    }

    /// <summary>Returns a cached value, or loads it once and caches it. Null results are never cached.</summary>
    public async Task<IImage?> GetAsync(
        TKey key,
        Func<CancellationToken, Task<IImage?>> factory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(factory);

        TaskCompletionSource<IImage?>? owner = null;
        Task<IImage?> request;

        lock (gate)
        {
            ObjectDisposedException.ThrowIf(isDisposed, this);
            if (index.TryGetValue(key, out var node))
            {
                Promote(node);
                return node.Value.Value;
            }

            if (!pending.TryGetValue(key, out request!))
            {
                owner = new TaskCompletionSource<IImage?>(TaskCreationOptions.RunContinuationsAsynchronously);
                request = owner.Task;
                pending[key] = request;
            }
        }

        if (owner is not null)
        {
            // Started outside the lock and never awaited inline, so a caller that gives up stops waiting
            // without holding back the load itself. Every failure is funnelled into the completion source.
            _ = RunLoadAsync(key, factory, owner);
        }

        return await request.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public bool TryGet(TKey key, out IImage? value)
    {
        ArgumentNullException.ThrowIfNull(key);

        lock (gate)
        {
            if (index.TryGetValue(key, out var node))
            {
                Promote(node);
                value = node.Value.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>Drops cached values and detaches in-flight loads without aborting callers waiting on them.</summary>
    public void Clear()
    {
        lock (gate)
        {
            ClearEntries();
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            ClearEntries();
        }

        try
        {
            lifetime.Cancel();
        }
        finally
        {
            lifetime.Dispose();
        }
    }

    private void ClearEntries()
    {
        index.Clear();
        recency.Clear();
        pending.Clear();
        totalBytes = 0;
    }

    private async Task RunLoadAsync(
        TKey key,
        Func<CancellationToken, Task<IImage?>> factory,
        TaskCompletionSource<IImage?> owner)
    {
        IImage? value = null;
        long size = 0;
        Exception? failure = null;

        try
        {
            value = await factory(lifetimeToken).ConfigureAwait(false);
            if (value is not null)
            {
                size = Math.Max(0, measure(value));
            }
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        lock (gate)
        {
            // Clear or disposal may have detached this load, and a newer request can share the same key.
            if (pending.TryGetValue(key, out var request) && ReferenceEquals(request, owner.Task))
            {
                if (failure is null && value is not null && size <= maxBytes)
                {
                    Store(key, value, size);
                }
                pending.Remove(key);
            }
        }

        if (failure is not null)
        {
            owner.TrySetException(failure);
        }
        else
        {
            owner.TrySetResult(value);
        }
    }

    private void Store(TKey key, IImage value, long size)
    {
        // Make room before adding so measured byte counts cannot overflow.
        while (recency.Count >= maxEntries || size > maxBytes - totalBytes)
        {
            var oldest = recency.Last!;
            recency.RemoveLast();
            index.Remove(oldest.Value.Key);
            totalBytes -= oldest.Value.Bytes;
        }

        var node = recency.AddFirst(new CacheEntry(key, value, size));
        index[key] = node;
        totalBytes += size;
    }

    private void Promote(LinkedListNode<CacheEntry> node)
    {
        if (node.List is null || ReferenceEquals(recency.First, node))
        {
            return;
        }

        recency.Remove(node);
        recency.AddFirst(node);
    }

    private readonly record struct CacheEntry(TKey Key, IImage Value, long Bytes);
}
