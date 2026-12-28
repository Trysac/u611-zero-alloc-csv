namespace Trysac.ZeroAllocCsv;

/// <summary>The single error type of this library: malformed CSV, invalid UTF-8, a limit exceeded or a value that cannot be converted.</summary>
public sealed class CsvFormatException : FormatException
{
    private const string DefaultCode = "csv_format";
    private const int MaxClipped = 50;

    /// <summary>Creates an exception with a default message.</summary>
    public CsvFormatException()
        : this(DefaultCode, "invalid CSV", 0, 0, null, -1)
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    /// <param name="message">The message.</param>
    public CsvFormatException(string message)
        : this(DefaultCode, message, 0, 0, null, -1)
    {
    }

    /// <summary>Creates an exception with a message and a cause.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public CsvFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = DefaultCode;
        ByteOffset = -1;
    }

    internal CsvFormatException(string code, string message, int row, int column, string? columnName, long byteOffset)
        : base(message)
    {
        Code = code;
        Row = row;
        Column = column;
        ColumnName = columnName;
        ByteOffset = byteOffset;
    }

    /// <summary>Stable machine-readable code, for example <c>unclosed_quote</c>, <c>field_too_long</c> or <c>invalid_value</c>.</summary>
    public string Code { get; }

    /// <summary>1-based row (record) number, 0 when unknown. The header is row 1.</summary>
    public int Row { get; }

    /// <summary>1-based field number inside the row, 0 when unknown.</summary>
    public int Column { get; }

    /// <summary>Header name of the column concerned, when there is one.</summary>
    public string? ColumnName { get; }

    /// <summary>Byte offset in the input for UTF-8 errors, -1 otherwise.</summary>
    public long ByteOffset { get; }

    internal static string Clip(string text)
    {
        return text.Length <= MaxClipped ? text : string.Concat(text.AsSpan(0, MaxClipped), "...");
    }
}
