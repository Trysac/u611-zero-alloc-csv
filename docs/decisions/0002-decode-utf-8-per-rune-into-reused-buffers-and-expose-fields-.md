# Decode UTF-8 per rune into reused buffers and expose fields as spans

Status: accepted (generated, pending human review)

## Context

Reading a large CSV with strings creates millions of short-lived objects. The reader must give typed access without a string per field, accept any buffer size (including 1 byte per read), and report the byte offset of invalid UTF-8. Only the .NET base library is allowed.

## Decision

CsvReader decodes UTF-8 itself with Rune.DecodeFromUtf8 from a small byte buffer. A state machine writes the unescaped row into one reused char array with an offset array, and CsvRow (a ref struct) hands out slices of it. Typed access uses ISpanParsable<T>.TryParse in the invariant culture, with explicit NumberStyles.Float for floating point types so that thousands separators are not accepted. The input is a Stream; pipelines are used through PipeReader.AsStream().

## Consequences

Reading allocates nothing per row after the buffers have grown, and a field cut by the buffer is handled by keeping fewer than 4 incomplete bytes. Fields are valid only until the next Read, and CsvRow cannot be stored or used in async code. Per-rune decoding is simple and exact but is not SIMD-optimised. Row and field limits bound memory for untrusted input.
