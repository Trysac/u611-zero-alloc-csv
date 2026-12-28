namespace Trysac.ZeroAllocCsv;

/// <summary>Settings shared by <see cref="CsvReader"/> and <see cref="CsvWriter"/>.</summary>
public sealed class CsvOptions
{
    private const int MaxBufferSize = 1 << 24;

    /// <summary>Field separator; must not be a quote or a line end. Default <c>,</c>.</summary>
    public char Delimiter { get; init; } = ',';

    /// <summary>Reader: the first row holds the column names. Default true.</summary>
    public bool HasHeader { get; init; } = true;

    /// <summary>Reader: an empty line is skipped instead of being a row with one empty field. Default false.</summary>
    public bool SkipEmptyLines { get; init; }

    /// <summary>Reader: rows may have a different number of fields than the header. Default false.</summary>
    public bool AllowRagged { get; init; }

    /// <summary>Writer: put an apostrophe before a field starting with =, +, - or @ (spreadsheet formula injection). Default false.</summary>
    public bool EscapeFormulas { get; init; }

    /// <summary>Maximum length of a field in UTF-16 chars. Default 1,048,576.</summary>
    public int MaxFieldLength { get; init; } = 1_048_576;

    /// <summary>Reader: maximum number of fields in a row. Default 16,384.</summary>
    public int MaxFieldsPerRow { get; init; } = 16_384;

    /// <summary>Reader: maximum number of UTF-16 chars in a row. Default 16,777,216.</summary>
    public int MaxRowLength { get; init; } = 16_777_216;

    /// <summary>Reader: bytes requested from the stream per read, 1 to 16,777,216. Default 4096.</summary>
    public int BufferSize { get; init; } = 4096;

    internal static CsvOptions Check(CsvOptions? options)
    {
        var o = options ?? new CsvOptions();
        if (o.Delimiter is '"' or '\r' or '\n')
        {
            throw new ArgumentException("delimiter must not be a quote or a line end", nameof(options));
        }
        if (o.MaxFieldLength < 1 || o.MaxFieldsPerRow < 1 || o.MaxRowLength < 1 || o.BufferSize < 1 || o.BufferSize > MaxBufferSize)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "limits and BufferSize must be positive (BufferSize at most 16777216)");
        }
        return o;
    }
}
