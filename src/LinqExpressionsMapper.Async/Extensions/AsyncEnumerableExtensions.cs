using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace LinqExpressionsMapper.Async
{
    /// <summary>
    /// Async-sequence helpers: batching, prefetching through a bounded channel,
    /// flattening, async selects and side-effect taps, plus parallel execution
    /// through <see cref="ParallelExecutor{TElement}"/>.
    /// Ported from the maintained Wisk.Common copy (Extensions/AsyncEnumerableExtensions.cs).
    /// Note: this package's netstandard2.0 asset additionally depends on
    /// Microsoft.Bcl.AsyncInterfaces and System.Threading.Channels (both inbox
    /// on net8.0+). On net10.0+ the BCL's own System.Linq.AsyncEnumerable
    /// covers Select/Where; these helpers add Prefetch, Parallel, Tap and
    /// Batch on top, and backport the whole surface to older frameworks.
    /// </summary>
    public static class AsyncEnumerableExtensions
    {
        public static ParallelExecutor<TElement> Parallel<TElement>(this IAsyncEnumerable<TElement> source, ParallelOptions parallelOptions)
            => new ParallelExecutor<TElement>(source, parallelOptions);

        public static ParallelExecutor<TElement> Parallel<TElement>(this IEnumerable<TElement> source, ParallelOptions parallelOptions)
            => new ParallelExecutor<TElement>(source, parallelOptions);

        public static async IAsyncEnumerable<TSource[]> Batch<TSource>(this IAsyncEnumerable<TSource> source, int size)
        {
            TSource[]? bucket = null;
            var count = 0;

            await foreach (var item in source)
            {
                if (bucket == null)
                    bucket = new TSource[size];

                bucket[count++] = item;
                if (count != size)
                    continue;

                yield return bucket;

                bucket = null;
                count = 0;
            }

            if (bucket != null && count > 0)
                yield return bucket.Take(count).ToArray();
        }

        public static async IAsyncEnumerable<TElement> Prefetch<TElement>(this IAsyncEnumerable<TElement> source, int prefetchCount, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (prefetchCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(prefetchCount), "Prefetch count must be greater than 0.");

            var channel = Channel.CreateBounded<TElement>(new BoundedChannelOptions(prefetchCount)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleWriter = true,
                SingleReader = true
            });

            var fetchTask = FetchData(source, channel, cancellationToken);

            while (await channel.Reader.WaitToReadAsync(cancellationToken))
                while (channel.Reader.TryRead(out var item))
                    yield return item;

            await channel.Reader.Completion;

            await fetchTask;
        }

        private static async Task FetchData<TElement>(IAsyncEnumerable<TElement> source, Channel<TElement> channel, CancellationToken cancellationToken)
        {
            try
            {
                await foreach (var item in source.WithCancellation(cancellationToken))
                    await channel.Writer.WriteAsync(item, cancellationToken);

                channel.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                channel.Writer.TryComplete(ex);
                throw;
            }
        }

        public static async IAsyncEnumerable<TSource> ConcatAll<TSource>(this IEnumerable<IAsyncEnumerable<TSource>> sources)
        {
            foreach (var source in sources)
                await foreach (var item in source)
                    yield return item;
        }

        public static async IAsyncEnumerable<TDest> SelectAsync<TSource, TDest>(this IAsyncEnumerable<TSource> source, Func<TSource, Task<TDest>> select)
        {
            await foreach (var item in source)
                yield return await select(item);
        }

        public static async IAsyncEnumerable<TSource> SelectMany<TSource>(this IAsyncEnumerable<IEnumerable<TSource>> source)
        {
            await foreach (var batch in source)
                foreach (var item in batch)
                    yield return item;
        }

        public static async IAsyncEnumerable<TSource> Tap<TSource>(this IAsyncEnumerable<TSource> source, Action<TSource> tap)
        {
            await foreach (var item in source)
            {
                tap(item);
                yield return item;
            }
        }

        public static async IAsyncEnumerable<TSource> TapAsync<TSource>(this IAsyncEnumerable<TSource> source, Func<TSource, Task> execute)
        {
            await foreach (var item in source)
            {
                await execute(item);
                yield return item;
            }
        }
    }

    /// <summary>
    /// Executes elements in parallel (bounded by
    /// <see cref="ParallelOptions.MaxDegreeOfParallelism"/>) and streams
    /// non-null results as they complete. Ported from Wisk.Common; the
    /// throttling is implemented with a semaphore instead of
    /// <c>Parallel.ForEachAsync</c> so the netstandard2.0 asset works too.
    /// </summary>
    public class ParallelExecutor<TElement>
    {
        private readonly ParallelOptions _parallelOptions;
        private readonly IEnumerable<TElement>? _sourceEnumerable = null;
        private readonly IAsyncEnumerable<TElement>? _sourceAsyncEnumerable = null;

        public ParallelExecutor(IEnumerable<TElement> sourceEnumerable, ParallelOptions parallelOptions)
        {
            _sourceEnumerable = sourceEnumerable;
            _sourceAsyncEnumerable = null;
            _parallelOptions = parallelOptions;
        }

        public ParallelExecutor(IAsyncEnumerable<TElement> sourceAsyncEnumerable, ParallelOptions parallelOptions)
        {
            _sourceEnumerable = null;
            _sourceAsyncEnumerable = sourceAsyncEnumerable;
            _parallelOptions = parallelOptions;
        }

        /// <summary>
        /// Executes source in parallel and returns results as IAsyncEnumerable yielded as they complete.
        /// Null results are not returned.
        /// </summary>
        /// <param name="execute">Execution result, null result won't be returned</param>
        public IAsyncEnumerable<TResult> Execute<TResult>(Func<TElement, CancellationToken, Task<TResult?>> execute)
        {
            Channel<TResult> results = Channel.CreateUnbounded<TResult>();

            var _ = ExecuteAllInParallel(results, execute);

            // Manual loop instead of ChannelReader.ReadAllAsync, which the
            // netstandard2.0 asset of System.Threading.Channels lacks.
            return ReadAll(results.Reader, _parallelOptions.CancellationToken);
        }

        private static async IAsyncEnumerable<TResult> ReadAll<TResult>(ChannelReader<TResult> reader, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            while (await reader.WaitToReadAsync(cancellationToken))
                while (reader.TryRead(out var item))
                    yield return item;

            await reader.Completion;
        }

        private async Task ExecuteAllInParallel<TResult>(Channel<TResult> results, Func<TElement, CancellationToken, Task<TResult?>> execute)
        {
            try
            {
                var cancellationToken = _parallelOptions.CancellationToken;
                int degreeOfParallelism = _parallelOptions.MaxDegreeOfParallelism > 0
                    ? _parallelOptions.MaxDegreeOfParallelism
                    : Environment.ProcessorCount;

                using (var throttle = new SemaphoreSlim(degreeOfParallelism))
                {
                    async Task RunItem(TElement element)
                    {
                        await throttle.WaitAsync(cancellationToken);

                        try
                        {
                            var result = await execute(element, cancellationToken);
                            if (result != null)
                                results.Writer.TryWrite(result);
                        }
                        finally
                        {
                            throttle.Release();
                        }
                    }

                    var tasks = new List<Task>();

                    if (_sourceEnumerable != null)
                    {
                        foreach (var element in _sourceEnumerable)
                            tasks.Add(RunItem(element));
                    }
                    else if (_sourceAsyncEnumerable != null)
                    {
                        await foreach (var element in _sourceAsyncEnumerable.WithCancellation(cancellationToken))
                            tasks.Add(RunItem(element));
                    }
                    else
                    {
                        throw new InvalidOperationException("Both _sourceEnumerable and _sourceAsyncEnumerable was not initialized");
                    }

                    await Task.WhenAll(tasks);
                }

                results.Writer.Complete();
            }
            catch (Exception ex)
            {
                results.Writer.Complete(ex);
            }
        }
    }
}
