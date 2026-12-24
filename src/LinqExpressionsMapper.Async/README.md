# LinqExpressionsMapper.Async

**Async-stream helpers for `IAsyncEnumerable<T>`**, in the
`LinqExpressionsMapper.Async` namespace — the companion package to
[LinqExpressionsMapper](https://www.nuget.org/packages/LinqExpressionsMapper).
It is opt-in on purpose: the core package stays dependency-free on every
framework, and only consumers who stream async sequences pull this one in.

- License: Apache-2.0
- Author: Boris Sotsky ([github.com/esolCrusador](https://github.com/esolCrusador))

## Install

```bash
dotnet add package LinqExpressionsMapper.Async --version 4.2.4
```

Targets **.NET Standard 2.0**, **.NET 8**, **.NET 10** and **.NET 11**.
Add `using LinqExpressionsMapper.Async;` — the extensions live there.

## What's in it

- **`Prefetch(count, token)`** — bounded-channel lookahead: the producer
  runs ahead of the consumer by up to `count` items, order preserved.
  Handling one item prefetches exactly one more; cancelling stops the
  producer instead of draining the source.
- **`Parallel(options)` / `ParallelExecutor`** — throttled parallel
  execution (`MaxDegreeOfParallelism`) over a sync or async source;
  `Execute(...)` streams non-null results as they complete.
- **`Batch(size)`** — chunk an async source into arrays.
- **`SelectAsync(selector)`**, **`SelectMany()`** (flattening),
  **`ConcatAll()`**, **`Tap(action)` / `TapAsync(action)`** — async
  selects and side-effect taps (logging, metrics, checkpoints).

```csharp
await foreach (var student in context.Students.AsAsyncEnumerable()
    .Prefetch(16, cancellationToken)
    .SelectAsync(s => EnrichAsync(s, cancellationToken)))
{
    // ...
}

await foreach (var enriched in students
    .Parallel(new ParallelOptions { MaxDegreeOfParallelism = 4 })
    .Execute(EnrichAsync))
{
    // null results are skipped; order is completion order
}
```

Working example: [sample 15-async-enumerable](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/15-async-enumerable)
in the Samples repo.

## .NET 10+ note

.NET 10 ships a built-in `System.Linq.AsyncEnumerable` (`Select`, `Where`,
… with `ValueTask` overloads). There is no conflict with this package:
`SelectAsync` and the flattening `SelectMany()` have different names/signatures
than the BCL operators, and `Prefetch`, `Parallel`, `Tap`/`TapAsync` and
`Batch` have no BCL equivalents. On net10.0+ prefer the BCL for plain
select/where and use this package for the extras; on net8.0 and
netstandard2.0 this package backports the whole surface.

## Dependencies

- net8.0 / net10.0 / net11.0 assets: **none** (`IAsyncEnumerable` and
  channels are inbox).
- netstandard2.0 asset: `Microsoft.Bcl.AsyncInterfaces` +
  `System.Threading.Channels` (both 8.0.0), pulled transitively only
  when you consume this package on an old framework.
