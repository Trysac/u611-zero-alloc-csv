using System.Buffers;
using System.Text;

namespace Trysac.ZeroAllocCsv;

/// <summary>
/// Forward-only CSV reader over a UTF-8 stream (RFC 4180). Rows are exposed as spans over reused buffers,
/// so reading allocates nothing per row once the buffers have reached their working size.
/// </summary>
public sealed class CsvReader : IDisposable
{
    private const int FieldStart = 0;
    private const int Unquoted = 1;
    private const int Quoted = 2;
    private const int AfterQuote = 3;
    private const int MaxPartialUtf8 = 4;

    private readonly Stream _stream;
    private readonly bool _leaveOpen;
    private readonly CsvOptions _options;
    private readonly char _delimiter;
    private readonly byte[] _bytes;
    private int _bytePos;
    private int _byteEnd;
    private long _byteBase;
    private bool _eof;
    private bool _atStart = true;
    private bool _skipLf;
    private bool _disposed;
    private bool _started;
    private bool _hasCurrent;
    private char[] _chars = new char[1024];
    private int[] _offsets = new int[17];
    private int _fieldCount;
    private int _charLength;
    private int _row;
    private int _expected = -1;
    private string[] _headers = [];
    private Dictionary<string, int>? _index;

    /// <summary>Creates a reader.</summary>
    /// <param name="stream">Readable UTF-8 stream; a leading byte order mark is skipped.</param>
    /// <param name="options">Options, or null for the defaults.</param>
    /// <param name="leaveOpen">Keep the stream open when the reader is disposed.</param>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="ArgumentException">The stream is not readable or the options are invalid.</exception>
    public CsvReader(Stream stream, CsvOptions? options = null, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("stream must be readable", nameof(stream));
        }
        _options = CsvOptions.Check(options);
        _stream = stream;
        _leaveOpen = leaveOpen;
        _delimiter = _options.Delimiter;
        _bytes = new byte[_options.BufferSize + MaxPartialUtf8];
    }

    /// <summary>The header names; empty when <see cref="CsvOptions.HasHeader"/> is false or before the first read.</summary>
    public IReadOnlyList<string> Headers => _headers;

    /// <summary>1-based number of the last row read; the header is row 1.</summary>
    public int RowNumber => _row;

    /// <summary>The current row, valid until the next <see cref="Read"/>.</summary>
    /// <exception cref="InvalidOperationException">No row has been read, or the end was reached.</exception>
    public CsvRow Current
    {
        get
        {
            if (!_hasCurrent)
            {
                throw new InvalidOperationException("no current row; call Read first");
            }
            return new CsvRow(this, _chars, _offsets, _fieldCount, _row);
        }
    }

    /// <summary>Creates a reader over a string (encoded as UTF-8).</summary>
    /// <param name="text">The CSV text.</param>
    /// <param name="options">Options, or null for the defaults.</param>
    /// <returns>A new reader.</returns>
    public static CsvReader FromString(string text, CsvOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new CsvReader(new MemoryStream(Encoding.UTF8.GetBytes(text)), options);
    }

    /// <summary>Advances to the next row.</summary>
    /// <returns>False at the end of the input.</returns>
    /// <exception cref="CsvFormatException">Malformed input, invalid UTF-8, a limit exceeded, duplicate headers or a ragged row.</exception>
    public bool Read()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _hasCurrent = false;
        if (!_started)
        {
            _started = true;
            if (_options.HasHeader && !ReadHeader())
            {
                return false;
            }
        }
        if (!ReadRecord())
        {
            return false;
        }
        if (_expected < 0)
        {
            _expected = _fieldCount;
        }
        else if (!_options.AllowRagged && _fieldCount != _expected)
        {
            throw new CsvFormatException(
                "field_count_mismatch",
                FormattableString.Invariant($"row has {_fieldCount} fields, expected {_expected} (row {_row})"),
                _row,
                Math.Min(_fieldCount, _expected) + 1,
                null,
                -1);
        }
        _hasCurrent = true;
        return true;
    }

    /// <summary>Releases the stream unless it was left open.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _hasCurrent = false;
        if (!_leaveOpen)
        {
            _stream.Dispose();
        }
    }

    internal int ColumnIndex(string name)
    {
        return _index is not null && _index.TryGetValue(name, out var i) ? i : -1;
    }

    internal string? HeaderAt(int index)
    {
        return index < _headers.Length ? _headers[index] : null;
    }

    private bool ReadHeader()
    {
        if (!ReadRecord())
        {
            return false;
        }
        var headers = new string[_fieldCount];
        var index = new Dictionary<string, int>(_fieldCount, StringComparer.Ordinal);
        for (var i = 0; i < headers.Length; i++)
        {
            var name = new ReadOnlySpan<char>(_chars, _offsets[i], _offsets[i + 1] - _offsets[i]).ToString();
            headers[i] = name;
            if (!index.TryAdd(name, i))
            {
                var clipped = CsvFormatException.Clip(name);
                throw new CsvFormatException(
                    "duplicate_header",
                    FormattableString.Invariant($"duplicate header '{clipped}' (row {_row}, column {i + 1})"),
                    _row,
                    i + 1,
                    clipped,
                    -1);
            }
        }
        _headers = headers;
        _index = index;
        _expected = headers.Length;
        return true;
    }

    private bool ReadRecord()
    {
        while (true)
        {
            _fieldCount = 0;
            _charLength = 0;
            _offsets[0] = 0;
            var state = FieldStart;
            var any = false;
            var skipped = false;
            while (!skipped)
            {
                var c = NextRune();
                if (_skipLf)
                {
                    _skipLf = false;
                    if (c == '\n')
                    {
                        continue;
                    }
                }
                if (c < 0)
                {
                    if (state == Quoted)
                    {
                        throw ParseError("unclosed_quote", "unclosed quote");
                    }
                    if (!any)
                    {
                        return false;
                    }
                    EndField();
                    _row++;
                    return true;
                }
                any = true;
                if (state == Quoted)
                {
                    if (c == '"')
                    {
                        state = AfterQuote;
                    }
                    else
                    {
                        Append(c);
                    }
                    continue;
                }
                if (state == AfterQuote)
                {
                    if (c == '"')
                    {
                        Append(c);
                        state = Quoted;
                        continue;
                    }
                    if (c == _delimiter)
                    {
                        EndField();
                        state = FieldStart;
                        continue;
                    }
                    if (c == '\r' || c == '\n')
                    {
                        _skipLf = c == '\r';
                        EndField();
                        _row++;
                        return true;
                    }
                    throw ParseError("unexpected_character", "unexpected character after quote");
                }
                if (c == _delimiter)
                {
                    EndField();
                    state = FieldStart;
                    continue;
                }
                if (c == '\r' || c == '\n')
                {
                    _skipLf = c == '\r';
                    if (state == FieldStart && _fieldCount == 0 && _options.SkipEmptyLines)
                    {
                        _row++;
                        skipped = true;
                        continue;
                    }
                    EndField();
                    _row++;
                    return true;
                }
                if (state == FieldStart && c == '"')
                {
                    state = Quoted;
                    continue;
                }
                Append(c);
                state = Unquoted;
            }
        }
    }

    private void Append(int c)
    {
        if (_charLength + 2 > _chars.Length)
        {
            Array.Resize(ref _chars, _chars.Length * 2);
        }
        if (c < 0x10000)
        {
            _chars[_charLength++] = (char)c;
        }
        else
        {
            var v = c - 0x10000;
            _chars[_charLength++] = (char)(0xD800 + (v >> 10));
            _chars[_charLength++] = (char)(0xDC00 + (v & 0x3FF));
        }
        if (_charLength - _offsets[_fieldCount] > _options.MaxFieldLength)
        {
            throw ParseError("field_too_long", "field too long");
        }
        if (_charLength > _options.MaxRowLength)
        {
            throw ParseError("row_too_long", "row too long");
        }
    }

    private void EndField()
    {
        if (_fieldCount >= _options.MaxFieldsPerRow)
        {
            throw ParseError("too_many_fields", "too many fields");
        }
        if (_fieldCount + 2 > _offsets.Length)
        {
            Array.Resize(ref _offsets, _offsets.Length * 2);
        }
        _fieldCount++;
        _offsets[_fieldCount] = _charLength;
    }

    private CsvFormatException ParseError(string code, string what)
    {
        return new CsvFormatException(
            code,
            FormattableString.Invariant($"{what} (row {_row + 1}, column {_fieldCount + 1})"),
            _row + 1,
            _fieldCount + 1,
            null,
            -1);
    }

    private int NextRune()
    {
        while (true)
        {
            if (_bytePos < _byteEnd)
            {
                int b = _bytes[_bytePos];
                if (b < 0x80)
                {
                    _bytePos++;
                    _atStart = false;
                    return b;
                }
                var status = Rune.DecodeFromUtf8(new ReadOnlySpan<byte>(_bytes, _bytePos, _byteEnd - _bytePos), out var rune, out var consumed);
                if (status == OperationStatus.Done)
                {
                    _bytePos += consumed;
                    var first = _atStart;
                    _atStart = false;
                    if (first && rune.Value == 0xFEFF)
                    {
                        continue;
                    }
                    return rune.Value;
                }
                if (status == OperationStatus.InvalidData || _eof)
                {
                    var offset = _byteBase + _bytePos;
                    throw new CsvFormatException(
                        "invalid_utf8",
                        FormattableString.Invariant($"invalid UTF-8 at byte offset {offset} (row {_row + 1})"),
                        _row + 1,
                        _fieldCount + 1,
                        null,
                        offset);
                }
            }
            else if (_eof)
            {
                return -1;
            }
            Fill();
        }
    }

    private void Fill()
    {
        var rest = _byteEnd - _bytePos;
        if (rest > 0 && _bytePos > 0)
        {
            Array.Copy(_bytes, _bytePos, _bytes, 0, rest);
        }
        _byteBase += _bytePos;
        _bytePos = 0;
        _byteEnd = rest;
        var n = _stream.Read(_bytes, _byteEnd, Math.Min(_options.BufferSize, _bytes.Length - _byteEnd));
        if (n <= 0)
        {
            _eof = true;
        }
        else
        {
            _byteEnd += n;
        }
    }
}
