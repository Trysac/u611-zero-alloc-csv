# Security notes

## Threat model

`Trysac.ZeroAllocCsv` is a pure library without I/O of its own; it reads from and writes to the `Stream` the caller provides.

Defended:

- **Untrusted input size**: field length, fields per row, row length and buffer size are limited by `CsvOptions` (defaults 1,048,576, 16,384, 16,777,216 and 4096). Exceeding a limit throws `CsvFormatException` with code `field_too_long`, `too_many_fields` or `row_too_long`.
- **Invalid encoding**: invalid UTF-8 throws `CsvFormatException` with the byte offset; invalid UTF-16 passed to the writer throws.
- **Ragged or duplicate headers**: a row with a different field count throws unless `AllowRagged` is set; duplicate header names throw.
- **Spreadsheet formula injection**: with `EscapeFormulas = true` the writer prefixes fields starting with `=`, `+`, `-` or `@` with an apostrophe. It is off by default.

Not defended:

- The formula escape is opt-in; with it off, exported text can run as a formula in a spreadsheet.
- The library does not sanitise content beyond these rules and does not check the meaning of field values.
- Limits are checked per field and per row; the total size of the input is not limited by the library itself.
- Memory use of a row is bounded by the limits, but the caller's own handling of the returned text is not controlled.
- No authentication, encryption or access control: the library trusts the stream it is given.

## Supply chain

The library depends only on the .NET base class library. Build and test packages are pinned by lock files restored in locked mode, and the factory runs vulnerability checks over them (`dotnet list package --vulnerable`, OSV-Scanner). Secrets are scanned with gitleaks.

## Publishing

Releases are git tags. The package is not published to nuget.org; no API key is stored in the repository.

To report a vulnerability, see [SECURITY.md](../SECURITY.md).
