# AGENTS.md — LinqExpressionsMapper (lib)

LINQ extensions library for EF/other ORMs. Define a projection once as
`ISelectExpression<TSource, TDest>` (or a properties mapper), register it
with the static `Mapper` cache, reuse via `Project().To<T>()` /
`Mapper.From(...).To<T>()`.

## Build / test / pack

```bash
dotnet build LinqExpressionsMapper.slnx                 # all TFMs: netstandard2.0;net8.0;net10.0;net11.0
dotnet test LinqExpressionsMapper.slnx --filter "Category=Fast"
dotnet pack src/LinqExpressionsMapper/LinqExpressionsMapper.csproj -c Release -o artifacts/pack
```

- `global.json` pins SDK `10.0.100` with `rollForward: latestMajor` — a
  machine/CI with only .NET 11 SDK builds everything; with only .NET 10 the
  `net11.0` asset fails. CI installs both 10.x and 11.x
  (`actions/setup-dotnet@v4`; do **not** add `include-prerelease` — that input
  doesn't exist on v4 and only adds annotations; `11.0.x` resolves anyway).
- Solution is `LinqExpressionsMapper.slnx` at the repo root; projects live
  under `src/LinqExpressionsMapper` and `src/LinqExpressionsMapper.Test`.

## Hard-won lessons (read before changing things)

- **Strong-naming is intentional.** `SignAssembly` + `esolCrusador.snk` is
  kept from 3.x so consumers bound to the strong-named 3.5.1 keep working.
  Don't drop it casually.
- **T4 outputs are checked in.** `Resolvers/SelectsResolver/SelectResolvers.cs`
  and `Cultures/Culture.cs` are generated from `.tt` templates. Edit the
  template if you must change them; the outputs must compile as-is
  (SDK globbing) — don't regenerate with VS-era tooling.
- **Nullable:** `Directory.Build.props` enables nullable and suppresses the
  legacy diagnostic families (CS1591, CS1712, CS8600–CS8625) with a comment.
  New/changed public signatures must be annotated correctly; don't widen
  the NoWarn list.
- **No runtime dependencies** in the package — by design. `Microsoft.SourceLink.GitHub`
  is build-only (`PrivateAssets=All`). Current pin is `11.0.101`:
  8.0.0/10.0.x trigger NU1902 (GHSA-23fw-v26w-5fgq in `Microsoft.Build.Tasks.Git`).
  `SuppressTfmSupportBuildWarnings` is set because SourceLink 11's transitive
  `System.IO.Hashing` warns about net8.0 build support.
- **`Mapper` cache is process-global.** Registration overwrites per
  `(TSource, TDest)` pair. Tests must use a **distinct destination type per
  test** (xUnit runs classes in parallel).
- **Caching semantics** (verified in `SelectResolvers.cs`): plain
  `ISelectExpression` caches the built tree (factory runs once); dynamic
  re-invokes the factory every resolution; parameterized caches per
  parameter value; unregistered pairs fall back to `TDest` as its own
  container via `Activator` (dest must be public with a public ctor), else
  `NotSupportedException`.
- **Bug-fix behavior to preserve** (v4.1.2, found by tests): the
  `IEnumerable<KeyValuePair<...>>` `Sort` overload starts with `OrderBy`
  (continueSort=false) and flips to `ThenBy`; flags enums render members
  in **alphabetical order of folded names** and strip the leading
  delimiter with `Substring(startIndex)` — not `Substring(start, int.MaxValue)`.
- **JoinTo / Merge (4.2.1):** ported from the owner's maintained copy in
  `D:\Public\Wisk\Libraries\Common\Wisk.Common` (`Extensions/JoinBuilder.cs`,
  `Extensions/MergeExecutor.cs`, `FullOuterGroupJoin`/`ZipMerge`/`TryFirst`
  from `Extensions/EnumerableExtensions.cs`). Lives in
  `Extensions/JoinBuilder.cs`, `Extensions/MergeExecutor.cs`,
  `Extensions/EnumerableJoinExtensions.cs`, all in the **`LinqExpressionsMapper`**
  namespace (since 4.2.4, previously `System.Linq`) — consumers add
  `using LinqExpressionsMapper;`. Deliberately **not** ported: `AggregateExpressions`,
  `Union` (we have `InheritInit`), `ByKeyComparer`, executable `Invoke`
  (placeholder-only semantics stay), the dictionary-`ExpressionRebinder`
  refactor. Merge callback semantics are pinned by `MergeExecutorTests`:
  matched pairs fire Update+CreateOrUpdate+DeleteOrUpdate (all three,
  gated by `IsChanged`); missing-list auto-creation only when the matching
  Many-handler is set. `TryFirst` omits `[MaybeNullWhen]` — unavailable on
  netstandard2.0.
- **Async split (4.2.3):** `AsyncEnumerableExtensions`/`ParallelExecutor`
  live in the separate **`LinqExpressionsMapper.Async`** package
  (`src/LinqExpressionsMapper.Async`, tests in `.Async.Test`), NOT in core —
  its netstandard2.0 asset is the only one carrying
  `Microsoft.Bcl.AsyncInterfaces` + `System.Threading.Channels`; core is
  dependency-free on all TFMs (verified in packed nuspecs). Versions are
  **independent per package**: `publish.yml` is a manual `workflow_dispatch`
  with a package dropdown (core / Async / Both) — bump `<Version>` only in
  the csproj of the package that changed and select only it. Trusted
  Publishing glob must be `LinqExpressionsMapper*`. Types live in the
  **`LinqExpressionsMapper.Async`** namespace (since 4.2.4; 4.2.3 had
  `System.Linq`, moved before anyone consumed it). On net10+
  there is no clash with BCL `System.Linq.AsyncEnumerable`
  (`SelectAsync`/parameterless `SelectMany` differ from BCL
  `Select`/`SelectMany(selector)`).
- **Versioning:** each csproj's `Version` is that package's own next release
  (both currently `4.2.4`); `publish.yml` packs the csproj
  version unless its optional override input is given. The owner explicitly avoided `.0` releases —
  don't propose `x.0.0`. **Never push a tag or publish without the owner's
  explicit go-ahead.** Trusted Publishing policy on nuget.org is configured
  and Active (owner `esolCrusador`, repo `LinqExpressionsMapper`, workflow
  `publish.yml`, scope "Push new packages and package versions", glob
  `LinqExpressionsMapper`) — 4.1.2 published successfully through it on
  2026-12-23.
- The Samples repo consumes this repo as the **published NuGet package**
  (pinned `PackageReference` per sample csproj; submodule scheme retired
  with 4.2.1). Land lib changes first, publish (tag → Trusted Publishing →
  nuget.org listing), then bump the pinned versions there — never reference
  an unpublished build, and never the reverse order.

## Conventions

- xUnit + Shouldly tests, Fast/Slow tiers (Fast = in-memory LINQ incl. the
  EF Core provider-translation proof on SQLite; Slow = same bodies on
  PostgreSQL via Testcontainers, `EfCoreProviderTests`). CI runs Fast only;
  Slow needs Docker and is opt-in (`--filter "Category=Slow"`).
- Docs: root `README.md` is the package README (embedded via
  `PackageReadmeFile`) — keep snippets compiling; `docs/migration-*.md`
  for major-version consumer notes.
- Author identity everywhere: **Boris Sotsky (esolCrusador)**, Apache-2.0.
