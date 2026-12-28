# Project record

## Objective

CSV reader and writer for .NET over Span, following RFC 4180, with no heap allocation per row and typed access. Reading a large CSV file with strings creates millions of short-lived objects; this library avoids them.

## Scope

- In scope: streaming RFC 4180 reading and writing over UTF-8 streams, fields as spans over reused buffers, typed access through `ISpanParsable<T>` in the invariant culture, options and limits, and the stable error type `CsvFormatException`.
- Out of scope: mapping to classes, guessing the separator, Excel files, SIMD code, and any dependency beyond the .NET base class library. `System.IO.Pipelines` is not used directly; a `PipeReader` can be wrapped with `AsStream()`.

## Timeline

| Date | Event                                                 |
| ---- | ----------------------------------------------------- |
| 2026 | Repository created from the factory utility template. |

## Effort metrics

Measured values only; a value that has not been measured stays "pending measurement".

| Metric                  | Value               |
| ----------------------- | ------------------- |
| Tokens (input / output) | 443707 / 80013      |
| Hours (human)           | pending measurement |
| Cost (USD)              | 0.6395              |
