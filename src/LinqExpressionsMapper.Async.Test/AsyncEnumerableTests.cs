using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Async.Test;

/// <summary>
/// Tests for <c>AsyncEnumerableExtensions</c> + <c>ParallelExecutor</c>
/// (ported from the maintained Wisk.Common copy): batching, prefetching,
/// flattening, async selects/taps and parallel execution semantics
/// (null results skipped, errors propagated through the stream).
/// </summary>
public class AsyncEnumerableTests
{
    private static async IAsyncEnumerable<T> Source<T>(params T[] items)
    {
        foreach (var item in items)
        {
            await Task.Yield();
            yield return item;
        }
    }

    private static async Task<List<T>> CollectAsync<T>(IAsyncEnumerable<T> source)
    {
        var list = new List<T>();
        await foreach (var item in source)
            list.Add(item);
        return list;
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Batch_GroupsItems_AndYieldsRemainder()
    {
        var batches = await CollectAsync(Source(1, 2, 3, 4, 5, 6, 7).Batch(3));

        batches.Count.ShouldBe(3);
        batches[0].ShouldBe(new[] { 1, 2, 3 });
        batches[1].ShouldBe(new[] { 4, 5, 6 });
        batches[2].ShouldBe(new[] { 7 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Batch_EmptySource_YieldsNothing()
    {
        var batches = await CollectAsync(Source<int>().Batch(2));

        batches.ShouldBeEmpty();
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Prefetch_PreservesOrder()
    {
        var items = await CollectAsync(Source(1, 2, 3, 4, 5).Prefetch(2, CancellationToken.None));

        items.ShouldBe(new[] { 1, 2, 3, 4, 5 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Prefetch_NonPositiveCount_ThrowsOnEnumeration()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await CollectAsync(Source(1).Prefetch(0, CancellationToken.None)));
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task ConcatAll_FlattensSequentially()
    {
        var items = await CollectAsync(new[] { Source(1, 2), Source<int>(), Source(3) }.ConcatAll());

        items.ShouldBe(new[] { 1, 2, 3 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task SelectAsync_TransformsItems()
    {
        var items = await CollectAsync(Source(1, 2, 3).SelectAsync(async x =>
        {
            await Task.Yield();
            return x * 10;
        }));

        items.ShouldBe(new[] { 10, 20, 30 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task SelectMany_FlattensBatches()
    {
        var items = await CollectAsync(Source(new[] { 1, 2 }, new[] { 3 }).SelectMany());

        items.ShouldBe(new[] { 1, 2, 3 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Tap_ObservesItems_WithoutChangingStream()
    {
        var seen = new List<int>();

        var items = await CollectAsync(Source(1, 2, 3).Tap(seen.Add));

        items.ShouldBe(new[] { 1, 2, 3 });
        seen.ShouldBe(new[] { 1, 2, 3 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task TapAsync_ObservesItems()
    {
        var seen = new List<int>();

        var items = await CollectAsync(Source(1, 2).TapAsync(async x =>
        {
            await Task.Yield();
            seen.Add(x);
        }));

        items.ShouldBe(new[] { 1, 2 });
        seen.ShouldBe(new[] { 1, 2 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Parallel_SkipsNullResults()
    {
        var results = await CollectAsync(
            new[] { 1, 2, 3, 4 }
                .Parallel(new ParallelOptions { MaxDegreeOfParallelism = 2 })
                .Execute<int?>(async (x, ct) =>
                {
                    await Task.Yield();
                    return x % 2 == 0 ? (int?) (x * 10) : null;
                }));

        results.Select(x => x!.Value).OrderBy(x => x).ShouldBe(new[] { 20, 40 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Parallel_OverAsyncSource_ExecutesAll()
    {
        var results = await CollectAsync(
            Source(1, 2, 3)
                .Parallel(new ParallelOptions { MaxDegreeOfParallelism = 2 })
                .Execute<int>(async (x, ct) =>
                {
                    await Task.Yield();
                    return x + 100;
                }));

        results.OrderBy(x => x).ShouldBe(new[] { 101, 102, 103 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Parallel_EmptySource_YieldsNothing()
    {
        var results = await CollectAsync(
            Array.Empty<int>()
                .Parallel(new ParallelOptions())
                .Execute<int?>((x, ct) => Task.FromResult<int?>(x)));

        results.ShouldBeEmpty();
    }

    private static async Task UntilAsync(Func<bool> condition, string description)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"Timed out waiting for: {description}");
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// The core Prefetch contract with prefetchCount=2: while the consumer is
    /// blocked handling item 1, the producer fills the bounded buffer (2) and
    /// blocks on the next write — production stops at handled(1) + buffer(2) +
    /// the one item pulled but not yet written (4). Releasing one handled item
    /// lets exactly one more item be produced. Cancelling stops both sides:
    /// consumption faults with OperationCanceledException and production
    /// never advances again.
    /// </summary>
    [Trait("Category", "Fast")]
    [Fact]
    public async Task Prefetch_BoundedBuffer_SlidesWithHandling_AndStopsOnCancel()
    {
        var produced = 0;
        var handled = new List<int>();
        var gates = Enumerable.Range(1, 10)
            .ToDictionary(i => i, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        using var cts = new CancellationTokenSource();

        async IAsyncEnumerable<int> CountingSource()
        {
            for (var i = 1; i <= 10; i++)
            {
                Interlocked.Increment(ref produced);
                await Task.Yield();
                yield return i;
            }
        }

        async Task Consume()
        {
            await foreach (var item in CountingSource().Prefetch(2, CancellationToken.None).WithCancellation(cts.Token))
            {
                lock (handled)
                    handled.Add(item);
                await gates[item].Task;
            }
        }

        var consumeTask = Consume();
        try
        {
            // Consumer holds item 1 (blocked on gate 1); producer fills buffer
            // with 2,3 and blocks writing 4 => produced settles at 4.
            await UntilAsync(() => Volatile.Read(ref produced) >= 4, "prefetch buffer fill");
            await Task.Delay(200); // settle: production must not run ahead unboundedly
            Volatile.Read(ref produced).ShouldBe(4, "producer ran ahead of the bounded buffer");
            lock (handled)
                handled.ShouldBe(new[] { 1 });

            // Handle item 1 => exactly one more item is produced.
            gates[1].TrySetResult();
            await UntilAsync(() => Volatile.Read(ref produced) >= 5, "one produced after handling item 1");
            await Task.Delay(200);
            Volatile.Read(ref produced).ShouldBe(5, "handling one item must prefetch exactly one more");
            lock (handled)
                handled.ShouldBe(new[] { 1, 2 });

            // Handle item 2 => exactly one more again.
            gates[2].TrySetResult();
            await UntilAsync(() => Volatile.Read(ref produced) >= 6, "one produced after handling item 2");
            await Task.Delay(200);
            Volatile.Read(ref produced).ShouldBe(6);
            lock (handled)
                handled.ShouldBe(new[] { 1, 2, 3 });

            // Stop: cancel + release the gate the consumer is blocked on.
            // Consumption must end promptly and production must never advance.
            int producedAtStop = Volatile.Read(ref produced);
            cts.Cancel();
            foreach (var gate in gates.Values)
                gate.TrySetResult();

            try
            {
                await consumeTask;
                Assert.Fail("Expected OperationCanceledException.");
            }
            catch (OperationCanceledException)
            {
                // expected: the consumer loop observes the cancelled token
            }

            await Task.Delay(200);
            Volatile.Read(ref produced).ShouldBe(producedAtStop, "producer kept fetching after cancellation");
        }
        finally
        {
            cts.Cancel();
            foreach (var gate in gates.Values)
                gate.TrySetResult();
        }
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Prefetch_SourceException_PropagatesAfterBufferedItems()
    {
        async IAsyncEnumerable<int> FailingSource()
        {
            yield return 1;
            await Task.Yield();
            yield return 2;
            await Task.Yield();
            throw new InvalidOperationException("source boom");
        }

        var collected = new List<int>();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var item in FailingSource().Prefetch(2, CancellationToken.None))
                collected.Add(item);
        });

        collected.ShouldBe(new[] { 1, 2 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Prefetch_EmptySource_YieldsNothing()
    {
        var items = await CollectAsync(Source<int>().Prefetch(2, CancellationToken.None));

        items.ShouldBeEmpty();
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Prefetch_SingleItem_PassesThrough()
    {
        var items = await CollectAsync(Source(42).Prefetch(1, CancellationToken.None));

        items.ShouldBe(new[] { 42 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public async Task Parallel_Exception_PropagatesToStream()
    {
        var stream = new[] { 1, 2, 3 }
            .Parallel(new ParallelOptions { MaxDegreeOfParallelism = 1 })
            .Execute<int?>((x, ct) =>
            {
                if (x == 2)
                    throw new InvalidOperationException("boom");
                return Task.FromResult<int?>(x);
            });

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await CollectAsync(stream));
    }
}
