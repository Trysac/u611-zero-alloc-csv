namespace Trysac.ZeroAllocCsv;

/// <summary>
/// The current row of a <see cref="CsvReader"/>. Fields are spans over the reader's buffer: they are valid
/// only until the next call to <see cref="CsvReader.Read"/>.
/// </summary>
public readonly ref struct CsvRow
{
    private readonly CsvReader _reader;
    private readonly ReadOnlySpan<char> _chars;
    private readonly ReadOnlySpan<int> _offsets;

    internal CsvRow(CsvReader reader, ReadOnlySpan<char> chars, ReadOnlySpan<int> offsets, int fieldCount, int rowNumber)
    {
        _reader = reader;
        _chars = chars;
        _offsets = offsets;
        FieldCount = fieldCount;
        RowNumber = rowNumber;
    }

    /// <summary>Number of fields in the row.</summary>
    public int FieldCount { get; }

    /// <summary>1-based row number; the header is row 1.</summary>
    public int RowNumber { get; }

    /// <summary>The unescaped text of a field.</summary>
    /// <param name="index">0-based field index.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the row.</exception>
    public ReadOnlySpan<char> this[int index]
    {
        get
        {
            if ((uint)index >= (uint)FieldCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            var start = _offsets[index];
            return _chars.Slice(start, _offsets[index + 1] - start);
        }
    }

    /// <summary>The unescaped text of a field, found by header name.</summary>
    /// <param name="name">The header name.</param>
    /// <exception cref="CsvFormatException">Unknown column, or the row has no such field.</exception>
    public ReadOnlySpan<char> this[string name] => this[Resolve(name)];

    /// <summary>Converts a field with <c>T.TryParse</c> in the invariant culture, without creating a string.</summary>
    /// <typeparam name="T">The target type.</typeparam>
    /// <param name="index">0-based field index.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="CsvFormatException">The field cannot be converted (code <c>invalid_value</c>).</exception>
    public T Get<T>(int index)
        where T : ISpanParsable<T>
    {
        var span = this[index];
        if (!CsvValue.TryParse<T>(span, out var value))
        {
            throw InvalidValue(_reader.HeaderAt(index), index + 1);
        }
        return value!;
    }

    /// <summary>Converts a field found by header name.</summary>
    /// <typeparam name="T">The target type.</typeparam>
    /// <param name="name">The header name.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="CsvFormatException">Unknown column or invalid value; the exception carries the column name.</exception>
    public T Get<T>(string name)
        where T : ISpanParsable<T>
    {
        var index = Resolve(name);
        if (!CsvValue.TryParse<T>(this[index], out var value))
        {
            throw InvalidValue(name, index + 1);
        }
        return value!;
    }

    private CsvFormatException InvalidValue(string? column, int position)
    {
        var label = column is null ? FormattableString.Invariant($"#{position}") : CsvFormatException.Clip(column);
        return new CsvFormatException(
            "invalid_value",
            FormattableString.Invariant($"invalid value for column '{label}' (row {RowNumber})"),
            RowNumber,
            position,
            column is null ? null : CsvFormatException.Clip(column),
            -1);
    }

    private int Resolve(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var index = _reader.ColumnIndex(name);
        var clipped = CsvFormatException.Clip(name);
        if (index < 0)
        {
            throw new CsvFormatException(
                "unknown_column",
                FormattableString.Invariant($"unknown column '{clipped}' (row {RowNumber})"),
                RowNumber,
                0,
                clipped,
                -1);
        }
        if (index >= FieldCount)
        {
            throw new CsvFormatException(
                "missing_field",
                FormattableString.Invariant($"row has no field for column '{clipped}' (row {RowNumber})"),
                RowNumber,
                index + 1,
                clipped,
                -1);
        }
        return index;
    }
}
