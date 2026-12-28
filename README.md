# zero-alloc-csv

CSV reader and writer for .NET over Span, following RFC 4180, with no heap allocation per row and typed access. Namespace: `Trysac.ZeroAllocCsv`. It uses only the .NET base class library.

Reading a large CSV file with strings creates millions of objects that live for one row. This library gives each field as a `ReadOnlySpan<char>` over a reused buffer and converts it to a number with no intermediate string.

## Install

The package is not published. Install from the repository:

```
git clone https://github.com/Trysac/u611-zero-alloc-csv
dotnet add <your project> reference u611-zero-alloc-csv/src/Library.csproj
```

## Usage

```csharp
using Trysac.ZeroAllocCsv;

using var reader = CsvReader.FromString("name,age\nAda,36\nGrace,45\n");
var total = 0;
while (reader.Read())
{
    total += reader.Current.Get<int>("age");
}
Console.WriteLine(total); // 81
```

## Public API

- `CsvReader(Stream, CsvOptions? = null, bool leaveOpen = false)` and `CsvReader.FromString(string, CsvOptions?)`: forward-only reader of UTF-8 input; a byte order mark is skipped. `Read()` advances, `Current` returns the `CsvRow`, `Headers` and `RowNumber` describe the input.
- `CsvRow` (a `ref struct`): `FieldCount`, `RowNumber`, `row[int]` and `row[string]` return the unescaped text as a span, and `Get<T>(int)` / `Get<T>(string)` parse any `ISpanParsable<T>` in the invariant culture. Fields are valid only until the next `Read()`.
- `CsvWriter(Stream, CsvOptions? = null, bool leaveOpen = false)`: `WriteField(ReadOnlySpan<char>)`, `EndRow()`, `WriteRow(ReadOnlySpan<string>)`, `Flush()`. A field is quoted only when it contains the delimiter, a quote or a line end; rows end with CRLF.
- `CsvOptions`: `Delimiter` (default `,`), `HasHeader` (true), `SkipEmptyLines` (false), `AllowRagged` (false), `EscapeFormulas` (false), `MaxFieldLength` (1,048,576), `MaxFieldsPerRow` (16,384), `MaxRowLength` (16,777,216), `BufferSize` (4096, from 1 to 16,777,216).
- `CsvFormatException`: the only error type. It carries a stable `Code` (for example `unclosed_quote`, `field_too_long`, `invalid_value`, `duplicate_header`, `field_count_mismatch`), `Row`, `Column` (1-based field number), `ColumnName` and `ByteOffset` (UTF-8 errors, otherwise -1).

Floating point types and `decimal` are parsed with `NumberStyles.Float`, so `1,5` as `double` throws `CsvFormatException` with the column name.

A quote inside an unquoted field is kept literally.

## Formula injection

A spreadsheet runs a cell that starts with `=`, `+`, `-` or `@` as a formula, so untrusted text exported to CSV can run commands or leak data when the file is opened. With `EscapeFormulas = true` the writer puts `'` before such a field. It is off by default because it changes the data (a negative number becomes text). Enable it when exporting text you do not control. See [docs/SECURITY.md](docs/SECURITY.md).

## Limits

Field length, fields per row, row length and buffer size are limited by `CsvOptions`; a larger input throws `CsvFormatException`.

## How to verify

```
dotnet restore Library.sln --locked-mode
dotnet test Library.sln
dotnet run --project scripts/Check --
```

## Security

See [docs/SECURITY.md](docs/SECURITY.md).
