#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Xunit;

namespace SkyCD.Imaging.Tests.Rendering;

/// <summary>
/// Covers the bounded asynchronous cache that backs preview and thumbnail decoding: one load per key,
/// least-recently-used eviction inside hard entry and byte budgets, and cancellation that only affects the
/// caller that asked for it.
/// </summary>
public sealed class BoundedAsyncImageCacheTests
{
    [Fact]
    public async Task ConcurrentRequestsForOneKey_ShareASingleLoad()
    {
        using var cache = new BoundedAsyncImageCache<string>(8, 1024, image => ((Payload)image).Bytes);
        var loads = 0;

        var requests = new List<Task<IImage?>>();
        for (var i = 0; i < 16; i++)
        {
            requests.Add(cache.GetAsync("key", _ =>
            {
                Interlocked.Increment(ref loads);
                return Task.FromResult<IImage?>(new Payload(10));
            }));
        }

        var results = await Task.WhenAll(requests);

        Assert.Equal(1, loads);
        Assert.All(results, result => Assert.Same(results[0], result));
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public async Task EntryBudget_EvictsTheLeastRecentlyUsedValue()
    {
        using var cache = new BoundedAsyncImageCache<string>(2, 1024, image => ((Payload)image).Bytes);

        await cache.GetAsync("a", _ => Task.FromResult<IImage?>(new Payload(1)));
        await cache.GetAsync("b", _ => Task.FromResult<IImage?>(new Payload(1)));

        // Touch "a" so "b" becomes the least recently used entry.
        Assert.True(cache.TryGet("a", out _));

        await cache.GetAsync("c", _ => Task.FromResult<IImage?>(new Payload(1)));

        Assert.Equal(2, cache.Count);
        Assert.True(cache.TryGet("a", out _));
        Assert.True(cache.TryGet("c", out _));
        Assert.False(cache.TryGet("b", out _));
    }

    [Fact]
    public async Task ByteBudget_EvictsUntilTheBudgetIsMet()
    {
        using var cache = new BoundedAsyncImageCache<string>(64, 30, image => ((Payload)image).Bytes);

        await cache.GetAsync("a", _ => Task.FromResult<IImage?>(new Payload(10)));
        await cache.GetAsync("b", _ => Task.FromResult<IImage?>(new Payload(10)));
        await cache.GetAsync("c", _ => Task.FromResult<IImage?>(new Payload(10)));
        await cache.GetAsync("d", _ => Task.FromResult<IImage?>(new Payload(10)));

        Assert.Equal(3, cache.Count);
        Assert.Equal(30, cache.TotalBytes);
        Assert.False(cache.TryGet("a", out _));
        Assert.True(cache.TryGet("d", out _));
    }

    [Fact]
    public async Task ValueAboveTheWholeBudget_IsServedButNotRetained()
    {
        using var cache = new BoundedAsyncImageCache<string>(8, 10, image => ((Payload)image).Bytes);

        var served = await cache.GetAsync("huge", _ => Task.FromResult<IImage?>(new Payload(999)));

        Assert.NotNull(served);
        Assert.Equal(999, Assert.IsType<Payload>(served).Bytes);
        Assert.Equal(0, cache.Count);
        Assert.Equal(0, cache.TotalBytes);
    }

    [Fact]
    public async Task NullResults_AreNotCached()
    {
        using var cache = new BoundedAsyncImageCache<string>(8, 1024, image => ((Payload)image).Bytes);
        var loads = 0;

        for (var i = 0; i < 2; i++)
        {
            var result = await cache.GetAsync("missing", _ =>
            {
                loads++;
                return Task.FromResult<IImage?>(null);
            });
            Assert.Null(result);
        }

        Assert.Equal(2, loads);
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public async Task CancelledCaller_StopsWaitingWithoutAbortingTheSharedLoad()
    {
        using var cache = new BoundedAsyncImageCache<string>(8, 1024, image => ((Payload)image).Bytes);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancelled = new CancellationTokenSource();

        var first = cache.GetAsync("key", async _ =>
        {
            await release.Task;
            return new Payload(5);
        }, cancelled.Token);

        var second = cache.GetAsync("key", _ => Task.FromResult<IImage?>(new Payload(5)));

        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

        release.SetResult();
        var value = await second;

        Assert.NotNull(value);
        Assert.Equal(5, Assert.IsType<Payload>(value).Bytes);
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public async Task FailingLoad_IsNotCachedAndAllowsARetry()
    {
        using var cache = new BoundedAsyncImageCache<string>(8, 1024, image => ((Payload)image).Bytes);
        var attempts = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync("key", _ =>
        {
            attempts++;
            throw new InvalidOperationException("decode failed");
        }));

        var value = await cache.GetAsync("key", _ =>
        {
            attempts++;
            return Task.FromResult<IImage?>(new Payload(3));
        });

        Assert.Equal(2, attempts);
        Assert.NotNull(value);
        Assert.Equal(0, cache.PendingCount);
    }

    [Fact]
    public async Task Clear_ReleasesEveryCachedValue()
    {
        using var cache = new BoundedAsyncImageCache<string>(8, 1024, image => ((Payload)image).Bytes);

        await cache.GetAsync("a", _ => Task.FromResult<IImage?>(new Payload(10)));
        await cache.GetAsync("b", _ => Task.FromResult<IImage?>(new Payload(10)));

        cache.Clear();

        Assert.Equal(0, cache.Count);
        Assert.Equal(0, cache.TotalBytes);
        Assert.False(cache.TryGet("a", out _));
    }

    [Fact]
    public async Task DisposedCache_RejectsNewRequests()
    {
        var cache = new BoundedAsyncImageCache<string>(8, 1024, image => ((Payload)image).Bytes);
        await cache.GetAsync("a", _ => Task.FromResult<IImage?>(new Payload(1)));

        cache.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            cache.GetAsync("b", _ => Task.FromResult<IImage?>(new Payload(1))));
    }

    [Theory]
    [InlineData(0, 1024)]
    [InlineData(8, 0)]
    public void NonPositiveBudgets_AreRejected(int maxEntries, long maxBytes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new BoundedAsyncImageCache<string>(maxEntries, maxBytes, image => ((Payload)image).Bytes));
    }

    [Fact]
    public async Task Clear_DoesNotRepopulateTheCacheWithAnOlderLoad()
    {
        using var cache = new BoundedAsyncImageCache<string>(8, 1024, image => ((Payload)image).Bytes);
        var release = new TaskCompletionSource<IImage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var old = cache.GetAsync("key", _ => release.Task);
        cache.Clear();
        var freshImage = new Payload(3);
        Assert.Same(freshImage, await cache.GetAsync("key", _ => Task.FromResult<IImage?>(freshImage)));
        var oldImage = new Payload(2);
        release.SetResult(oldImage);
        Assert.Same(oldImage, await old);
        Assert.True(cache.TryGet("key", out var cached));
        Assert.Same(freshImage, cached);
    }

    private sealed record Payload(long Bytes) : IImage
    {
        public Size Size => new(16, 16);
        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) { }
    }
}
