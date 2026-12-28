# Testing

## Running

```sh
dotnet test Library.sln                # xUnit and FsCheck tests
dotnet run --project scripts/Check --  # every gate
```

## Existing tests

Tests live in `tests/`:

- `tests/CsvReaderTests.cs`: reader behaviour, including quoting, line ends, empty lines, typed access and errors.
- `tests/CsvWriterTests.cs`: writer behaviour, including quoting only when needed and formula escaping.
- `tests/CsvPropertyTests.cs`: FsCheck property tests comparing writing and reading back random tables.

The project file is `tests/Library.Tests.csproj`.

## Policy

- Tests exercise the public API and assert returned values, thrown exceptions and their codes.
- Tests are deterministic: no network, no wall clock, no dependence on test order.
- Each bug fix starts with a failing test that reproduces it.

## Layout

Tests use the namespace `Trysac.ZeroAllocCsv.Tests`. Fixtures, when used, go in `tests/fixtures/` and are read from `AppContext.BaseDirectory`.
