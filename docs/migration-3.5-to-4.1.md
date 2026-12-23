# Migrating from LinqExpressionsMapper 3.5.1 to 4.1.2

Version 4.1.2 is a packaging-focused major release. **No public API was
removed or renamed**, and the assembly remains strong-named with the same
key, so existing references keep binding.

## What changed

- **Target frameworks.** 3.5.1 shipped a single .NET Framework 4.0 Client
  asset. 4.1.2 ships `netstandard2.0`, `net8.0`, `net10.0` and `net11.0`
  assets and has **zero package dependencies**.
  - Modern .NET (5+) and .NET Core: pick up the nearest asset automatically.
  - .NET Framework consumers: use the `netstandard2.0` asset — requires
    **.NET Framework 4.6.2 or newer** on the consuming app. Apps still on
    .NET Framework 4.0–4.6.1 cannot consume 4.1.2 and should stay on 3.5.1
    (or upgrade the app).
- **Bug fixes** (found by the new automated test suite; 3.x had no tests):
  - `Sort`/`ThenSort` overloads taking
    `IEnumerable<KeyValuePair<string, ListSortDirection>>` passed inverted
    ordering flags — the first key produced `ThenBy` instead of `OrderBy`,
    yielding malformed expression trees. If you relied on the broken output
    ordering, expect correct `OrderBy`/`ThenBy` sequencing now.
  - The `[Flags]` enum-to-string expression used
    `Substring(startIndex, int.MaxValue)`, which throws
    `ArgumentOutOfRangeException` for every input — flags enums now render
    correctly. (Members are emitted in alphabetical order of their folded
    names, as before.)
- **Packaging.** Apache-2.0 license expression, embedded README, SourceLink
  symbol package (`LinqExpressionsMapper.4.1.2.snupkg`), repository metadata.

## What to do

```bash
dotnet add package LinqExpressionsMapper --version 4.1.2
```

1. Rebuild. No source changes are required for code that compiled against
   3.5.1.
2. If you are on .NET Framework < 4.6.2, upgrade the app framework first
   (the `netstandard2.0` asset is selected automatically from 4.6.2 up).
3. Re-run your tests — particularly anything using the
   `IEnumerable<KeyValuePair<...>>` sort overloads or flags-enum rendering,
   whose outputs changed from broken to correct.
