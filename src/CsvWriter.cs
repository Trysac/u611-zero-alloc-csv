using System.Buffers;
using System.Text;

namespace Trysac.ZeroAllocCsv;

/// <summary>CSV writer to a UTF-8 stream (RFC 4180). A field is quoted only when it contains the delimiter, a quote or a line end. Rows end with CRLF.</summary>
public sealed class CsvWriter : IDisposable
{
    private const int BufferChars = 4096;

    private readonly Stream _stream;
    private readonly bool _leaveOpen;
    private readonly CsvOptions _options;
    private readonly SearchValues<char> _special;
    private readonly Encoder _encoder = new UTF8Encoding(false, true).GetEncoder();
    private readonly char[] _chars = new char[BufferChars];
    private readonly byte[] _bytes = new byte[(BufferChars + 1) * 3];
    private int _length;
    private int _fields;
    private int _rows;
    private bool _disposed;

    /// <summary>Creates a writer.</summary>
    /// <param name="stream">Writable stream; UTF-8 without a byte order mark is written.</param>
    /// <param name="options">Options, or null for the defaults.</param>
    /// <param name="leaveOpen">Keep the stream open when the writer is disposed.</param>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="ArgumentException">The stream is not writable or the options are invalid.</exception>
    public CsvWriter(Stream stream, CsvOptions? options = null, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("stream must be writable", nameof(stream));
        }
        _options = CsvOptions.Check(options);
        _stream = stream;
        _leaveOpen = leaveOpen;
        _special = SearchValues.Create($"{_options.Delimiter}\"\r\n");
    }

    /// <summary>Writes one field, quoting it when needed.</summary>
    /// <param name="value">The field text.</param>
    /// <exception cref="CsvFormatException">The field is longer than <see cref="CsvOptions.MaxFieldLength"/> or is not valid UTF-16.</exception>
    public void WriteField(ReadOnlySpan<char> value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var formula = _options.EscapeFormulas && value.Length > 0 && value[0] is '=' or '+' or '-' or '@';
        var quote = value.IndexOfAny(_special) >= 0;
        // The limit is on the encoded field, as CsvReader counts it: quotes, doubled quotes and the formula prefix included.
        var encoded = value.Length + (formula ? 1 : 0) + (quote ? 2 : 0);
        foreach (var c in value)
        {
            if (c == '"')
            {
                encoded++;
            }
        }
        if (encoded > _options.MaxFieldLength)
        {
            throw Fail("field_too_long", "field too long");
        }
        if (_fields > 0)
        {
            Put(_options.Delimiter);
        }
        if (quote)
        {
            Put('"');
        }
        if (formula)
        {
            Put('\'');
        }
        foreach (var c in value)
        {
            if (c == '"')
            {
                Put('"');
            }
            Put(c);
        }
        if (quote)
        {
            Put('"');
        }
        _fields++;
    }

    /// <summary>Ends the current row with CRLF.</summary>
    public void EndRow()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Put('\r');
        Put('\n');
        _fields = 0;
        _rows++;
    }

    /// <summary>Writes a whole row; a null field is written as empty.</summary>
    /// <param name="fields">The fields.</param>
    public void WriteRow(params ReadOnlySpan<string?> fields)
    {
        foreach (var field in fields)
        {
            WriteField(field.AsSpan());
        }
        EndRow();
    }

    /// <summary>Writes buffered text to the stream and flushes it.</summary>
    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        FlushChars(false);
        _stream.Flush();
    }

    /// <summary>Flushes and releases the stream unless it was left open.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        try
        {
            FlushChars(true);
            _stream.Flush();
        }
        finally
        {
            if (!_leaveOpen)
            {
                _stream.Dispose();
            }
        }
    }

    private void Put(char c)
    {
        if (_length == _chars.Length)
        {
            FlushChars(false);
        }
        _chars[_length++] = c;
    }

    private void FlushChars(bool final)
    {
        int n;
        try
        {
            n = _encoder.GetBytes(new ReadOnlySpan<char>(_chars, 0, _length), _bytes, final);
        }
        catch (EncoderFallbackException)
        {
            _length = 0;
            throw Fail("invalid_utf16", "text is not valid UTF-16");
        }
        _length = 0;
        if (n > 0)
        {
            _stream.Write(_bytes, 0, n);
        }
    }

    private CsvFormatException Fail(string code, string what)
    {
        return new CsvFormatException(
            code,
            FormattableString.Invariant($"{what} (row {_rows + 1}, column {_fields + 1})"),
            _rows + 1,
            _fields + 1,
            null,
            -1);
    }
}
