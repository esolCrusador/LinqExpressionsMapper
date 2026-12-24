# LinqExpressionsMapper

**LINQ extensions library for Entity Framework and other .NET LINQ ORMs.**

Define each projection (or in-memory property mapping) **once**, register it with
`Mapper`, and reuse it everywhere through a small fluent cache API:
`queryable.Project().To<TModel>()` for translatable `IQueryable` projections and
`Mapper.From(source).To<TModel>()` / `enumerable.Map().To<TModel>()` for objects
already in memory. Projections can be composed — nested members, inheritance,
filtered collections, placeholders resolved with `ApplyExpressions()` — without
duplicating `Select` lambdas across controllers, services and tests.

- NuGet: [nuget.org/packages/LinqExpressionsMapper](https://www.nuget.org/packages/LinqExpressionsMapper)
  (92,926 downloads of the 3.x line as of December 2026)
- Samples: [github.com/esolCrusador/LinqExpressionsMapper.Samples](https://github.com/esolCrusador/LinqExpressionsMapper.Samples)
- License: Apache-2.0
- Author: Boris Sotsky ([github.com/esolCrusador](https://github.com/esolCrusador), boris.sotsky@gmail.com)

## Install

```bash
dotnet add package LinqExpressionsMapper --version 4.2.4
```

Version 4.2.4 targets **.NET Standard 2.0**, **.NET 8**, **.NET 10** and
**.NET 11** from a single package with **zero runtime dependencies** — it works
with EF Core, EF 6 (on .NET Framework 4.6.2+), NHibernate, LINQ to Objects, or any
other `IQueryable` provider. Coming from 3.5.1? See
[docs/migration-3.5-to-4.1.md](docs/migration-3.5-to-4.1.md).

Async-stream helpers (`Prefetch`, `Parallel`, `Batch`, `Tap`, …) ship as the
separate opt-in package
[LinqExpressionsMapper.Async](https://www.nuget.org/packages/LinqExpressionsMapper.Async),
so this core package stays dependency-free on every framework:

```bash
dotnet add package LinqExpressionsMapper.Async --version 4.2.4
```

## Quick start

This is a complete, compilable console program (the same shape as
[sample 01](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/01-simple-select)):

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using LinqExpressionsMapper;

class Student
{
    public int Id { get; set; }
    public string FirstMidName { get; set; } = "";
    public string LastName { get; set; } = "";
}

class StudentModel
{
    public int StudentId { get; set; }
    public string FullName { get; set; } = "";
}

// The projection is defined once, as a class implementing ISelectExpression.
class StudentModelMapper : ISelectExpression<Student, StudentModel>
{
    public Expression<Func<Student, StudentModel>> GetSelectExpression() =>
        student => new StudentModel
        {
            StudentId = student.Id,
            FullName = student.FirstMidName + " " + student.LastName,
        };
}

class Program
{
    static void Main()
    {
        Mapper.Register(new StudentModelMapper());

        var students = new List<Student>
        {
            new() { Id = 1, FirstMidName = "Carson", LastName = "Alexander" },
            new() { Id = 2, FirstMidName = "Meredith", LastName = "Alonso" },
        };

        // Project().To<T>() resolves the registered expression from the cache.
        foreach (var student in students.AsQueryable().Project().To<StudentModel>())
            Console.WriteLine($"{student.StudentId}: {student.FullName}");
    }
}
```

Output:

```text
1: Carson Alexander
2: Meredith Alonso
```

## How caching works

`Mapper` keeps a process-wide, thread-safe cache keyed by `(TSource, TDest)`.
What gets cached depends on the contract you register:

| Contract | Cached | Typical use |
| --- | --- | --- |
| `ISelectExpression<TSource, TDest>` | the built `Expression<Func<...>>` (factory invoked once) | stable projections |
| `ISelectDynamicExpression<TSource, TDest>` | only the factory delegate; `GetSelectExpression()` runs on **every** resolution | projections that depend on changing external state (e.g. `DateTime.Now`) |
| `ISelectExpression<TSource, TDest, TParam>` | per-parameter-value expressions | localized projections (`WithParam(Culture.DE)`) |
| `IPropertiesMapper<TSource, TDest>` | the `MapProperties` delegate | in-memory object-to-object mapping |

Re-registering a pair replaces the previous registration. If nothing is
registered, `TDest` itself is instantiated as the select container when it
implements `ISelectExpression<TSource, TDest>` (same for properties mapping:
`TDest` — or `TSource` — implementing `IPropertiesMapper` is used). If no
mapping exists for a pair, resolution throws `NotSupportedException`.

Working examples: [samples/03-dynamic-select](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/03-dynamic-select)
(dynamic factory re-invoked on every resolution),
[samples/10-culture-resolve](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/10-culture-resolve)
(per-parameter-value caching).

## API tour

### Registration

```csharp
Mapper.Register(new StudentModelMapper());          // one select expression
Mapper.Register(new StudentPropertiesMapper());     // one properties mapper
Mapper.RegisterAll(new AllMyMappers());             // IMultipleMappings: everything on the type
```

`RegisterAll` scans the object's interfaces (reflection interface map) and
registers every `ISelectExpression` / `ISelectDynamicExpression` /
`IPropertiesMapper` it implements. Passing an `IMultipleMappings` instance to
plain `Register` does the same thing.

**Working examples:** [samples/02-select-using-mapper](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/02-select-using-mapper)
(`Register` + explicit `Using<T>()`),
[samples/05-register-all](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/05-register-all)
(`RegisterAll` / `IMultipleMappings`).

### Projections (`IQueryable`)

```csharp
var query = context.Students
    .Where(s => s.EnrollmentDate >= new DateTime(2012, 1, 1))
    .Project().To<StudentModel>()                              // from cache / TDest itself
    .Project().To<StudentModel>(p => p.Using<StudentModelMapper>()) // explicit container type
    .ToList();
```

For parameterized projections:

```csharp
var localized = context.Courses
    .Project().To<CourseModel>(c => c.WithParam(Culture.DE));
```

and the expression-level equivalent `Mapper.From<Course>().To<CourseModel>()
.WithParam(Culture.DE).GetExpression()`.

**Working examples:** [samples/01-simple-select](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/01-simple-select)
(hand-written `Select` vs `Project().To<T>()`),
[samples/02-select-using-mapper](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/02-select-using-mapper)
(expression-level `From().To()` and explicit `Using<TSelect>()`),
[samples/10-culture-resolve](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/10-culture-resolve)
(parameterized `WithParam(Culture.DE)`).

### In-memory mapping

```csharp
StudentModel model = Mapper.From(student).To<StudentModel>();          // implicit conversion
var mapped = Mapper.From(student).To<StudentModel>().Map();            // same, explicit
Mapper.From(student).To(existingModel).Map();                          // into an existing instance
var models = students.Map().To<StudentModel>();                        // IEnumerable<T>
var models2 = students.Map().To<StudentModel>(m => m.Using<StudentModelMapper>());
```

**Working example:** [samples/04-properties-mapper](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/04-properties-mapper)
— `Mapper.From(source).To<T>()`, `Map().To<T>()` over enumerables, and
mapping into an existing instance, end to end.

### Fluent joins and merges (`JoinTo` / `Merge`)

For in-memory collections, `JoinTo` builds a keyed join between two
sequences in one fluent chain — bind the keys once, then pick the flavor:

```csharp
using System.Linq;
using LinqExpressionsMapper; // JoinTo lives in the LinqExpressionsMapper namespace

var lines = students.JoinTo(enrollments)
    .LeftKey(s => s.Id)
    .RightKey(e => e.StudentId)
    .LeftGroupJoin((s, group) =>
        $"{s.FirstMidName} {s.LastName}: [{string.Join(", ", group.Select(e => e.Course))}]");
```

Terminal operations: `Join` (inner), `LeftJoin` / `RightJoin` (outer; with a
default value for unmatched rows and/or a `hasRight` flag telling you whether
a match was found), `LeftGroupJoin` (one result per left element with its full
right group — the honest shape for one-to-many data, where `Join` would
multiply rows), and `FullOuterJoin` (matched, left-only and right-only keys).

`Merge()` turns the same builder into a **collection-sync executor**: describe
the desired state of a collection and what to do with each difference.

```csharp
existing.JoinTo(desired)
    .LeftKey(e => e.CourseId)
    .RightKey(d => d.CourseId)
    .Merge()
    .IsChanged((e, d) => e!.Grade != d!.Grade)   // gates the update family
    .Update((e, d) => { calls.Add($"update: {e.CourseId}"); e.Grade = d.Grade; })
    .Create(d => { calls.Add($"create: {d.CourseId}"); context.Enrollments.Add(new Enrollment { CourseID = d.CourseId }); })
    .Delete(e => { calls.Add($"delete: {e.CourseId}"); context.Enrollments.Remove(e); })
    .Execute();
```

Exact semantics (pinned by tests): a matched pair fires `Update` **and**
`CreateOrUpdate` **and** `DeleteOrUpdate` — all three — unless `IsChanged` is
set and returns false. Left-only elements fire `Delete` +
`DeleteOrUpdate(left, default)`; right-only elements fire `Create` +
`CreateOrUpdate(default, right)`. `CreateMany` / `DeleteMany` receive the full
missing lists at the end, and `Execute(missingInRight, missingInLeft)` can
collect them caller-side. For positional (index-keyed) sync there is
`ZipMerge`.

**Working examples:** [samples/11-join-to](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/11-join-to)
— every join flavor over PostgreSQL-loaded data;
[samples/12-merge](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/12-merge)
— merge over tracked EF entities + `SaveChanges`, plus positional `ZipMerge`.

### Async streams (`LinqExpressionsMapper.Async`)

`IAsyncEnumerable<T>` helpers in the `LinqExpressionsMapper.Async` namespace, shipped in the
separate opt-in `LinqExpressionsMapper.Async` package (add `using LinqExpressionsMapper.Async;` — no core-package dependency): `Batch`
(chunk into arrays), `Prefetch` (bounded-channel lookahead that preserves
order), `ConcatAll`, `SelectAsync`, `SelectMany`, `Tap`/`TapAsync`, and
`Parallel` — a throttled parallel executor that streams non-null results
as they complete:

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

**Working example:** [samples/15-async-enumerable](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/15-async-enumerable)
— EF `AsAsyncEnumerable()` streamed through `Prefetch`/`SelectAsync` and a
parallel enrich pass. (Only the Async package's netstandard2.0 asset
depends on `Microsoft.Bcl.AsyncInterfaces` + `System.Threading.Channels`;
its net8.0+ assets — and every asset of the core package — are
dependency-free. On .NET 10+ the BCL's own `System.Linq.AsyncEnumerable`
covers plain `Select`/`Where`; this package adds `Prefetch`, `Parallel`,
`Tap`/`TapAsync` and `Batch`, and backports the rest to older frameworks.)

### Composing projection expressions

Projections are plain `Expression<Func<TSource, TDest>>`, and the library ships
rewriters to build bigger projections from smaller registered ones:

- **`ApplyExpressions()`** — placeholder calls `expr.Invoke(arg)` and
  `expr.InvokeEnumerable(enumerable)` inside a projection are replaced with the
  body of `expr` (parameter-rebound) when you call `ApplyExpressions()`. This is
  how nested projections are inlined into one provider-translatable tree.
- **`InheritInit(baseExpression)`** (alias **`Union(baseExpression)`**) — extend a
  child projection with the members initialized by a base projection but not
  by the child.
- **`AddMemberInit(sourceMember, member, memberInit)`** — initialize a target
  member (single or collection) by projecting a source member with
  `memberInit`. There's also a same-source overload (member-only) and
  `ResolveMemberInit(...)` convenience overloads that pull the projection from
  the `Mapper` cache (including culture-parameterized variants).
- **`Continue(...)`, `Not()`, `EqualsExpression(...)`, `ConvertExpression(...)`,
  `Combine(...)`, `Join(...)`, `Concat(...)`** — small expression-algebra
  helpers used to assemble filters and projections programmatically.

- **`AggregateExpressions(resultSelector)`** — fold a list of
  `Expression<Func<TSource, TResult>>` into one by repeatedly applying a
  combining selector `Expression<Func<TResult, TResult, TResult>>`
  (left-associative). The classic use is OR-ing (or AND-ing) filter
  predicates built in a loop into a single predicate.

**Working examples:** [samples/06-init-inheritance](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/06-init-inheritance)
(`InheritInit`),
[samples/07-member-init](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/07-member-init)
(`AddMemberInit` over a filtered collection),
[samples/08-expressions-combination](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/08-expressions-combination)
(`Invoke`/`InvokeEnumerable` + `ApplyExpressions()`),
[samples/14-aggregate-expressions](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/14-aggregate-expressions)
(folding per-course predicates into one EF-translated filter).

### Filters

```csharp
public class StudentFilter : IFilterExpression<Student>
{
    public IEnumerable<Expression<Func<Student, bool>>> GetFilterExpressions()
    {
        yield return student => student.LastName.Contains("a");
        yield return student => student.Enrollments.Count >= 2;
    }
}

var query = context.Students.Where(new StudentFilter().GetFilter()); // segments AND-ed together
```

`GetFilter()` combines the segments with `&&` (and returns `x => true` for an
empty filter). `IAltFilterExpression` behaves identically for alternate filter
shapes, and `Combine(Expression.OrElse)` can OR segments together explicitly.

**Working example:** [samples/09-filter-and-sort](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/09-filter-and-sort)
— `IFilterExpression.GetFilter()` segments applied to a real query.

### Dynamic sorting by member path

```csharp
var ordered = context.Students
    .Sort("LastName", ListSortDirection.Ascending)
    .ThenSort("Enrollments.Count", ListSortDirection.Descending);
```

`Sort`/`ThenSort` build `OrderBy`/`ThenBy` calls from dotted member paths
(reflection over properties). The `IEnumerable<KeyValuePair<string,
ListSortDirection>>` overloads apply several keys in sequence.

**Working example:** [samples/09-filter-and-sort](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/09-filter-and-sort)
— the same folder also demonstrates dynamic `Sort`/`ThenSort` by member path.

### Ordering by a derived key (`ByKeyComparer`)

`ByKeyComparer.For<T>().Key(selector)` builds a `Comparer<T>` that compares
models by a derived key using the key's default comparer — handy inside
reusable components that accept an `IComparer<T>`:

```csharp
var ordered = students.OrderBy(s => s, ByKeyComparer.For<Student>().Key(s => s.LastName));
students.Sort(ByKeyComparer.For<Student>().Key(s => s.Score));
```

Comparing a null model on either side throws `ArgumentException`.

**Working example:** [samples/13-bykey-comparer](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/13-bykey-comparer)
— ordering students by last name and by score with the same builder shape.

### Enum-to-string expressions

`EnumExpressionExtensions.GetEnumToStringExpression<TEnum>(toString, ...)`
builds a translatable `Expression<Func<TEnum, string>>` (a chain of conditions,
no `Enum.ToString()` call in the tree) with overridable rendering for `null`
(default: `null`), the zero value (default: the name of the zero member, or
empty string when there is none) and the `[Flags]` delimiter (default `", "`).
Flags are emitted in alphabetical order of their folded names.

**Working example:** [samples/08-expressions-combination](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/08-expressions-combination)
— enum-to-string (`GradeString`) inside a composed projection.

### Culture-parameterized projections

`System.Globalization.Culture` (and `SpecificCulture`) enums ship with the
library. A select container can implement
`ISelectExpression<TSource, TDest, Culture>` and be resolved with
`WithParam(Culture.DE)`.

**Working example:** [samples/10-culture-resolve](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/10-culture-resolve)
— German titles with English fallback, resolved in SQL.

## Samples

Every feature above has a runnable sample in
[LinqExpressionsMapper.Samples](https://github.com/esolCrusador/LinqExpressionsMapper.Samples)
(EF Core + PostgreSQL via Testcontainers — Docker required, database seeded automatically, `dotnet run` and done; a `docker-compose.yaml` service is included for a long-lived database instead). Each link below goes
straight to the sample's folder — open it to find that feature's working
example (`Program.cs`) and its README:

| Sample | Teaches |
| --- | --- |
| [01-simple-select](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/01-simple-select) | hand-written select vs `Project().To<T>()` |
| [02-select-using-mapper](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/02-select-using-mapper) | `Register` + `From().To().Using<TSelect>()` |
| [03-dynamic-select](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/03-dynamic-select) | `ISelectDynamicExpression` (factory re-invoked) |
| [04-properties-mapper](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/04-properties-mapper) | `Mapper.From(source).To<T>()`, enumerable `Map().To<T>()` |
| [05-register-all](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/05-register-all) | `IMultipleMappings` + `Mapper.RegisterAll` |
| [06-init-inheritance](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/06-init-inheritance) | `InheritInit` projection composition |
| [07-member-init](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/07-member-init) | `AddMemberInit` over filtered collections |
| [08-expressions-combination](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/08-expressions-combination) | `Invoke`/`InvokeEnumerable` + `ApplyExpressions()` |
| [09-filter-and-sort](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/09-filter-and-sort) | `IFilterExpression`, dynamic `Sort`/`ThenSort` |
| [10-culture-resolve](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/10-culture-resolve) | culture-parameterized select expressions |
| [11-join-to](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/11-join-to) | fluent `JoinTo`: `Join` / `LeftJoin` / `LeftGroupJoin` / `FullOuterJoin` |
| [12-merge](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/12-merge) | `Merge()` collection sync (`Create`/`Update`/`Delete`, `IsChanged`, `ZipMerge`) over tracked EF entities |
| [13-bykey-comparer](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/13-bykey-comparer) | ordering by a derived key with `ByKeyComparer.For<T>().Key(...)` |
| [14-aggregate-expressions](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/14-aggregate-expressions) | folding per-course predicates with `AggregateExpressions((a, b) => a \|\| b)` into one EF query |
| [15-async-enumerable](https://github.com/esolCrusador/LinqExpressionsMapper.Samples/tree/main/samples/15-async-enumerable) | streaming EF results with `Prefetch`/`SelectAsync` and parallel execution via `AsyncEnumerableExtensions` |

## Building and testing

Requirements: a .NET SDK that can target all four TFMs (`global.json` pins
10.0.100 with `rollForward: latestMajor`, so an installed .NET 11 SDK is used
when present — needed for the `net11.0` asset).

```bash
git clone https://github.com/esolCrusador/LinqExpressionsMapper.git
cd LinqExpressionsMapper
dotnet build LinqExpressionsMapper.slnx
dotnet test LinqExpressionsMapper.slnx            # xUnit + Shouldly, Fast tier, no Docker
dotnet pack src/LinqExpressionsMapper/LinqExpressionsMapper.csproj -c Release
dotnet pack src/LinqExpressionsMapper.Async/LinqExpressionsMapper.Async.csproj -c Release
```

## Limitations

- The library produces expression trees; **your provider must be able to
  translate them**. Constructs like string concatenation, nested `Select`s and
  the enum-to-string condition chains translate on EF Core/SQLite (covered by
  tests and samples); exotic constructs may not translate on every provider.
- `Invoke`/`InvokeEnumerable` are **placeholders**: a projection containing
  them is not executable/translatable until `ApplyExpressions()` has resolved
  them.
- String-path sorting resolves members by reflection: a misspelled path fails
  at query-construction time, and paths must be real member chains.
- `Mapper` registrations are process-wide statics: registering the same
  `(TSource, TDest)` pair twice replaces the first registration (by design).
- The assembly is strong-named (as in 3.x); the `netstandard2.0` asset serves
  .NET Framework 4.6.2+ consumers. The .NET Framework 4.0 asset was dropped in
  4.x — see the migration doc.

## What's new

### 4.2.4

- **Namespaces scoped to the project names** (breaking for source consumers):
  extension types moved from `System.Linq` / `System.Linq.Expressions`
  into `LinqExpressionsMapper`, and the async helpers into
  `LinqExpressionsMapper.Async` — add the corresponding `using`.
  (4.2.3 had no adopters yet, so this lands in the same major line.)

### 4.2.3

- `Union(baseExpression)` — alias of `InheritInit` for composed projections.
- New companion package **`LinqExpressionsMapper.Async`** (first release
  4.2.3; versioned independently from the core package thereafter):
  `AsyncEnumerableExtensions` (+ `ParallelExecutor`) — async-stream helpers
  ported from Wisk.Common: `Batch`, `Prefetch`, `ConcatAll`, `SelectAsync`,
  `SelectMany`, `Tap`/`TapAsync`, and throttled parallel execution streaming
  non-null results. New sample 15. The core package is unchanged and stays
  dependency-free on every TFM; only the Async package's netstandard2.0
  asset carries `Microsoft.Bcl.AsyncInterfaces` + `System.Threading.Channels`.

### 4.2.2

- `AggregateExpressions(resultSelector)` — fold a list of expressions into
  one via a combining selector (left-associative), e.g. OR-ing filter
  predicates built in a loop. Ported from the maintained Wisk.Common copy.
- `ByKeyComparer.For<T>().Key(selector)` — a `Comparer<T>` that compares
  models by a derived key, for components that accept an `IComparer<T>`.
  New samples 13–14.

### 4.2.1

- New fluent in-memory join builder `JoinTo(...).LeftKey(...).RightKey(...)`
  with `Join` / `LeftJoin` / `RightJoin` / `LeftGroupJoin` / `FullOuterJoin`
  terminals, plus the `Merge()` collection-sync executor (`Create` /
  `Update` / `Delete` / `CreateOrUpdate` / `DeleteOrUpdate`, `IsChanged`
  gating, `CreateMany` / `DeleteMany`) and positional `ZipMerge` — ported
  from the long-maintained Wisk.Common copy. New samples 11–12.

### 4.1.2

- Multi-targeting: `netstandard2.0`, `net8.0`, `net10.0`, `net11.0` (was:
  .NET Framework 4.0 Client only). No public API removals; strong name kept.
- Real test suite (xUnit + Shouldly, EF Core SQLite translation tests) — the
  3.x line shipped without automated tests.
- Bug fixes found by the new tests: the `Sort`/`ThenSort`
  `IEnumerable<KeyValuePair<...>>` overloads passed inverted ordering flags
  (first key produced `ThenBy` instead of `OrderBy`), and the flags-enum
  expression used `Substring(start, int.MaxValue)`, which throws for every
  input.
- Modern NuGet packaging: Apache-2.0 license expression, embedded README,
  SourceLink + symbol package, repository metadata.

## Author

**Boris Sotsky** — [github.com/esolCrusador](https://github.com/esolCrusador) ·
boris.sotsky@gmail.com

## License

Apache-2.0. See [License.txt](License.txt).
