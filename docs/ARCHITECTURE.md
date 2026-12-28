# Architecture

`Trysac.ZeroAllocCsv` has five public types: `CsvReader`, `CsvRow`, `CsvWriter`, `CsvOptions` and `CsvFormatException`.

- `CsvReader` reads a UTF-8 stream into a byte buffer of `BufferSize + 4` bytes. Each rune is decoded with `Rune.DecodeFromUtf8`, which reports the byte offset of invalid input. Incomplete trailing bytes (fewer than 4) are moved to the front before the next read, so a character cut by the buffer is handled.
- A state machine (field start, unquoted, quoted, after quote) writes the unescaped text of a row into one reused `char[]`. Field boundaries go into a reused `int[]` of offsets, so a field is a slice of the char buffer.
- `CsvRow` is a `ref struct` over those arrays. `Get<T>` calls `T.TryParse` with the invariant culture. Floating point types and `decimal` use `NumberStyles.Float` explicitly, because the default style accepts thousands separators.
- `CsvWriter` buffers 4096 chars and encodes them with a stateful UTF-8 encoder, so a surrogate pair may be split between two flushes. Invalid UTF-16 throws.
- `CsvOptions` holds the settings and the limits, validated when a reader or writer is created. `CsvFormatException` is the only error type.

Line ends: `\r\n`, `\n` and `\r` end a row outside quotes. After `\r` the reader skips one following `\n`, so no lookahead across buffers is needed.

Limits: field length, fields per row, row length and buffer size are checked; exceeding them throws `CsvFormatException`. Nothing is cached between readers.
