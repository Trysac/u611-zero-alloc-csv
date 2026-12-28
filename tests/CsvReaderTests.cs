using System.Globalization;
using System.Text;
using Xunit;

namespace Trysac.ZeroAllocCsv.Tests;

internal static class TestData
{
    internal static readonly CsvOptions NoHeader = new() { HasHeader = false };

    internal static string Q(string text) => text.Replace('\'', '"');

    internal static List<string[]> ReadAll(Stream stream, CsvOptions? options = null)
    {
        using var reader = new CsvReader(stream, options ?? NoHeader);
        var rows = new List<string[]>();
        while (reader.Read())
        {
            var row = reader.Current;
            var fields = new string[row.FieldCount];
            for (var i = 0; i < fields.Length; i++)
            {
                fields[i] = row[i].ToString();
            }
            rows.Add(fields);
        }
        return rows;
    }

    internal static List<string[]> ReadText(string text, CsvOptions? options = null)
    {
        return ReadAll(new MemoryStream(Encoding.UTF8.GetBytes(text)), options);
    }

    internal static string Dump(List<string[]> rows)
    {
        return string.Join("/", rows.Select(r => string.Join("|", r)));
    }

    internal static string Write(Action<CsvWriter> body, CsvOptions? options = null)
    {
        using var ms = new MemoryStream();
        using (var writer = new CsvWriter(ms, options, leaveOpen: true))
        {
            body(writer);
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}

internal sealed class OneByteStream(byte[] data) : MemoryStream(data)
{
    public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));
}

internal sealed class WriteOnlyStream : MemoryStream
{
    public override bool CanRead => false;
}

public sealed class CsvReaderTests
{
    private const string BufferFixture = "id,name\r\n1,\"Zo\u00eb, \"\"the\"\" \U0001F600\"\n2,plain\r3,\"multi\nline\"";

    [Fact]
    public void QuotedFieldsAreUnescaped()
    {
        var rows = TestData.ReadText("a,\"b,c\",\"d\"\"e\"");
        Assert.Single(rows);
        Assert.Equal("a|b,c|d\"e", TestData.Dump(rows));
    }

    [Fact]
    public void AllLineEndsAreAccepted()
    {
        Assert.Equal("a/b/c/d", TestData.Dump(TestData.ReadText("a\r\nb\nc\rd")));
        Assert.Equal("a", TestData.Dump(TestData.ReadText("a\r\n")));
        Assert.Equal("a|b", TestData.Dump(TestData.ReadText("a,b")));
        Assert.Equal("x\r\ny|z/w", TestData.Dump(TestData.ReadText(TestData.Q("'x\r\ny',z\nw"), new CsvOptions { HasHeader = false, AllowRagged = true })));
    }

    [Fact]
    public void EmptyLinesAreRowsUnlessSkipped()
    {
        var rows = TestData.ReadText("a\n\nb\n");
        Assert.Equal("a//b", TestData.Dump(rows));
        Assert.Single(rows[1]);
        var skip = new CsvOptions { HasHeader = false, SkipEmptyLines = true };
        Assert.Equal("a/b", TestData.Dump(TestData.ReadText("a\n\nb\n", skip)));
        Assert.Equal("a/b", TestData.Dump(TestData.ReadText("a\r\n\r\nb", skip)));
        Assert.Equal(4, TestData.ReadText("a,,b,")[0].Length);
        Assert.Equal("a||b|", TestData.Dump(TestData.ReadText("a,,b,")));
        Assert.Single(TestData.ReadText("\n"));
        Assert.Empty(TestData.ReadText(string.Empty));
    }

    [Fact]
    public void UnclosedQuoteReportsRowAndColumn()
    {
        var ex = Assert.Throws<CsvFormatException>(() => TestData.ReadText(TestData.Q("a,b\nc,d\ne,'f\n")));
        Assert.Contains("unclosed quote", ex.Message);
        Assert.Equal("unclosed_quote", ex.Code);
        Assert.Equal(3, ex.Row);
        Assert.Equal(2, ex.Column);
    }

    [Fact]
    public void TextAfterClosingQuoteIsAnError()
    {
        var ex = Assert.Throws<CsvFormatException>(() => TestData.ReadText("a,\"b\"x"));
        Assert.Contains("unexpected character after quote", ex.Message);
        Assert.Equal("unexpected_character", ex.Code);
        Assert.Equal("a|b/c", TestData.Dump(TestData.ReadText(TestData.Q("a,'b'\r\nc"), new CsvOptions { HasHeader = false, AllowRagged = true })));
        Assert.Equal("a|b/c", TestData.Dump(TestData.ReadText(TestData.Q("a,'b'\nc"), new CsvOptions { HasHeader = false, AllowRagged = true })));
    }

    [Fact]
    public void QuoteInsideUnquotedFieldIsLiteral()
    {
        Assert.Equal("ab\"c|d", TestData.Dump(TestData.ReadText("ab\"c,d")));
    }

    [Fact]
    public void ReadingTenThousandRowsAllocatesNothingPerRow()
    {
        // 10,000 rows; the budget is 1,024 bytes in total.
        var sb = new StringBuilder("id,age\n");
        long expected = 0;
        for (var i = 0; i < 10_000; i++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{i},{i % 100}\n");
            expected += i % 100;
        }
        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        long warmSum = 0;
        using (var warm = new CsvReader(new MemoryStream(bytes)))
        {
            while (warm.Read())
            {
                warmSum += warm.Current.Get<int>("age");
            }
        }
        Assert.Equal(expected, warmSum);

        using var reader = new CsvReader(new MemoryStream(bytes));
        Assert.True(reader.Read());
        long sum = reader.Current.Get<int>("age");
        var rows = 1;
        var before = GC.GetAllocatedBytesForCurrentThread();
        while (reader.Read())
        {
            sum += reader.Current.Get<int>("age");
            rows++;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(10_000, rows);
        Assert.Equal(expected, sum);
        Assert.True(allocated < 1_024, "reading must allocate less than 1,024 bytes in total");
        Assert.True(allocated / (double)rows < 0.11, "less than 0.11 bytes per row");
    }

    [Fact]
    public void TypedAccessUsesTheInvariantCulture()
    {
        const string text = "d,g,b,m,f,h,i,l,s\n2024-05-06,11111111-2222-3333-4444-555555555555,true,1.50,2.5,3.5,-7,9000000000,hello\n";
        using var r = CsvReader.FromString(text);
        Assert.True(r.Read());
        var row = r.Current;
        Assert.Equal(new DateTime(2024, 5, 6), row.Get<DateTime>("d"));
        Assert.Equal(Guid.Parse("11111111-2222-3333-4444-555555555555"), row.Get<Guid>("g"));
        Assert.True(row.Get<bool>("b"));
        Assert.Equal(1.50m, row.Get<decimal>("m"));
        Assert.Equal(2.5f, row.Get<float>("f"));
        Assert.Equal((Half)3.5f, row.Get<Half>("h"));
        Assert.Equal(-7, row.Get<int>("i"));
        Assert.Equal(-7, row.Get<int>(6));
        Assert.Equal(9000000000L, row.Get<long>("l"));
        Assert.Equal(2.5d, row.Get<double>("f"));
        Assert.Equal("hello", row.Get<string>("s"));
        Assert.Equal("hello", row["s"].ToString());
        Assert.Equal(1, row.RowNumber - 1);
        Assert.Equal(9, row.FieldCount);
    }

    private static CsvFormatException Fails<T>()
        where T : ISpanParsable<T>
    {
        using var r = CsvReader.FromString(TestData.Q("age\n'1,5'\n"));
        Assert.True(r.Read());
        return Assert.Throws<CsvFormatException>(() => r.Current.Get<T>("age"));
    }

    [Fact]
    public void CommaDecimalIsRejectedWithTheColumnName()
    {
        // The text is 1,5 in a column named age.
        var ex = Fails<double>();
        Assert.Equal("age", ex.ColumnName);
        Assert.Equal("invalid_value", ex.Code);
        Assert.Contains("age", ex.Message);
        Assert.Equal("age", Fails<float>().ColumnName);
        Assert.Equal("age", Fails<decimal>().ColumnName);
        Assert.Equal("age", Fails<Half>().ColumnName);
        Assert.Equal("age", Fails<int>().ColumnName);
    }

    [Fact]
    public void InvalidValueByIndexUsesTheHeaderOrAPosition()
    {
        using var withHeader = CsvReader.FromString("age\nabc\n");
        Assert.True(withHeader.Read());
        var ex = Assert.Throws<CsvFormatException>(() => withHeader.Current.Get<int>(0));
        Assert.Equal("age", ex.ColumnName);
        using var noHeader = CsvReader.FromString("abc\n", TestData.NoHeader);
        Assert.True(noHeader.Read());
        var ex2 = Assert.Throws<CsvFormatException>(() => noHeader.Current.Get<int>(0));
        Assert.Null(ex2.ColumnName);
        Assert.Contains("#1", ex2.Message);
    }

    [Fact]
    public void ColumnAccessErrors()
    {
        using var r = CsvReader.FromString("a,b\n1\n", new CsvOptions { AllowRagged = true });
        Assert.True(r.Read());
        Assert.Equal("unknown_column", Assert.Throws<CsvFormatException>(() => r.Current.Get<int>("zzz")).Code);
        Assert.Equal("missing_field", Assert.Throws<CsvFormatException>(() => r.Current.Get<int>("b")).Code);
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = r.Current[5].Length; });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = r.Current[-1].Length; });
        Assert.Throws<ArgumentNullException>(() => { _ = r.Current[null!].Length; });
        Assert.Equal("a|b", string.Join("|", r.Headers));
        Assert.Equal(2, r.RowNumber);
    }

    [Fact(DisplayName = "every buffer size gives the same fields")]
    public void EveryBufferSizeGivesTheSameFields()
    {
        var bytes = Encoding.UTF8.GetBytes(BufferFixture);
        var baseline = TestData.Dump(TestData.ReadText(BufferFixture));
        Assert.Equal("id|name/1|Zo\u00eb, \"the\" \U0001F600/2|plain/3|multi\nline", baseline);
        for (var size = 1; size <= 64; size++)
        {
            var options = new CsvOptions { HasHeader = false, BufferSize = size };
            Assert.Equal(baseline, TestData.Dump(TestData.ReadAll(new MemoryStream(bytes), options)));
            Assert.Equal(baseline, TestData.Dump(TestData.ReadAll(new OneByteStream(bytes), options)));
        }
        Assert.Equal(baseline, TestData.Dump(TestData.ReadAll(new OneByteStream(bytes))));
    }

    [Fact]
    public void ByteOrderMarkIsNotPartOfTheFirstHeader()
    {
        var body = Encoding.UTF8.GetBytes("id,name\n1,a\n");
        var bytes = Encoding.UTF8.GetPreamble().Concat(body).ToArray();
        Assert.Equal(3, Encoding.UTF8.GetPreamble().Length);
        foreach (var size in new[] { 1, 2, 4096 })
        {
            using var r = new CsvReader(new MemoryStream(bytes), new CsvOptions { BufferSize = size });
            Assert.True(r.Read());
            Assert.Equal("id", r.Headers[0]);
            Assert.Equal(1, r.Current.Get<int>("id"));
            Assert.False(r.Read());
        }
    }

    [Fact(DisplayName = "invalid UTF-8 reports its byte offset")]
    public void InvalidUtf8ReportsItsByteOffset()
    {
        var bytes = Encoding.UTF8.GetBytes("id,name\n1,Ann\n22,").Concat(new byte[] { 0xFF }).Concat(Encoding.UTF8.GetBytes("x")).ToArray();
        foreach (var size in new[] { 1, 3, 4096 })
        {
            var ex = Assert.Throws<CsvFormatException>(() => TestData.ReadAll(new MemoryStream(bytes), new CsvOptions { BufferSize = size }));
            Assert.Equal(17, ex.ByteOffset);
            Assert.Equal("invalid_utf8", ex.Code);
            Assert.Contains("17", ex.Message);
        }
    }

    [Fact]
    public void TruncatedUtf8AtTheEndIsInvalid()
    {
        var bytes = Encoding.UTF8.GetBytes("a,").Concat(new byte[] { 0xC3 }).ToArray();
        var ex = Assert.Throws<CsvFormatException>(() => TestData.ReadAll(new MemoryStream(bytes)));
        Assert.Equal(2, ex.ByteOffset);
    }

    [Fact]
    public void FieldLengthIsLimited()
    {
        // MaxFieldLength is 1,048,576 by default.
        Assert.Equal(1_048_576, new CsvOptions().MaxFieldLength);
        var ok = TestData.ReadText(new string('a', 1_048_576));
        Assert.Equal(1_048_576, ok[0][0].Length);
        var ex = Assert.Throws<CsvFormatException>(() => TestData.ReadText(new string('a', 1_048_577)));
        Assert.Contains("field too long", ex.Message);
        Assert.Equal("field_too_long", ex.Code);
        var small = new CsvOptions { HasHeader = false, MaxFieldLength = 5 };
        Assert.Equal("abcde", TestData.ReadText("abcde", small)[0][0]);
        Assert.Throws<CsvFormatException>(() => TestData.ReadText(TestData.Q("'abcdef'"), small));
    }

    [Fact]
    public void RowAndFieldCountsAreLimited()
    {
        var row = Assert.Throws<CsvFormatException>(() => TestData.ReadText("abc,de", new CsvOptions { HasHeader = false, MaxRowLength = 4 }));
        Assert.Equal("row_too_long", row.Code);
        var fields = Assert.Throws<CsvFormatException>(() => TestData.ReadText("a,b,c", new CsvOptions { HasHeader = false, MaxFieldsPerRow = 2 }));
        Assert.Equal("too_many_fields", fields.Code);
        Assert.Equal(40, TestData.ReadText(string.Join(",", Enumerable.Repeat("x", 40)))[0].Length);
    }

    [Fact]
    public void DuplicateHeadersAreRejected()
    {
        using var r = CsvReader.FromString("id,name,id\n1,a,b\n");
        var ex = Assert.Throws<CsvFormatException>(() => r.Read());
        Assert.Contains("duplicate header 'id'", ex.Message);
        Assert.Equal("duplicate_header", ex.Code);
    }

    [Fact]
    public void RaggedRowsThrowUnlessAllowed()
    {
        using var r = CsvReader.FromString("a,b\n1,2\n3\n");
        Assert.True(r.Read());
        var ex = Assert.Throws<CsvFormatException>(() => r.Read());
        Assert.Equal("field_count_mismatch", ex.Code);
        Assert.Equal(3, ex.Row);
        Assert.Throws<CsvFormatException>(() => TestData.ReadText("1,2\n3\n"));
        var ragged = new CsvOptions { HasHeader = false, AllowRagged = true };
        Assert.Equal("1|2/3", TestData.Dump(TestData.ReadText("1,2\n3\n", ragged)));
    }

    [Fact]
    public void EmptyAndHeaderOnlyInputs()
    {
        using var empty = CsvReader.FromString(string.Empty);
        Assert.False(empty.Read());
        Assert.False(empty.Read());
        using var headerOnly = CsvReader.FromString("a,b\n");
        Assert.False(headerOnly.Read());
        Assert.Equal(2, headerOnly.Headers.Count);
        Assert.Throws<InvalidOperationException>(() => { _ = headerOnly.Current; });
    }

    [Fact]
    public void OtherDelimiters()
    {
        Assert.Equal("a|b,c/d", TestData.Dump(TestData.ReadText("a;b,c\nd", new CsvOptions { HasHeader = false, Delimiter = ';', AllowRagged = true }).Select(r => r.Length == 2 ? new[] { r[0], r[1] } : r).ToList()));
        Assert.Equal("a|b", TestData.Dump(TestData.ReadText("a\tb", new CsvOptions { HasHeader = false, Delimiter = '\t' })));
    }

    [Fact]
    public void LifecycleAndArguments()
    {
        var r = CsvReader.FromString("a\n1\n");
        Assert.Throws<InvalidOperationException>(() => { _ = r.Current; });
        Assert.True(r.Read());
        Assert.Equal(1, r.Current.Get<int>(0));
        Assert.False(r.Read());
        Assert.Throws<InvalidOperationException>(() => { _ = r.Current; });
        r.Dispose();
        r.Dispose();
        Assert.Throws<ObjectDisposedException>(() => r.Read());
        Assert.Throws<ArgumentNullException>(() => new CsvReader(null!));
        Assert.Throws<ArgumentNullException>(() => CsvReader.FromString(null!));
        Assert.Throws<ArgumentException>(() => new CsvReader(new WriteOnlyStream()));
        var ms = new MemoryStream(Encoding.UTF8.GetBytes("a"));
        new CsvReader(ms, null, leaveOpen: true).Dispose();
        Assert.True(ms.CanRead);
        var closed = new MemoryStream(Encoding.UTF8.GetBytes("a"));
        new CsvReader(closed).Dispose();
        Assert.False(closed.CanRead);
    }

    [Fact]
    public void OptionsAreValidated()
    {
        Assert.ThrowsAny<ArgumentException>(() => new CsvReader(new MemoryStream(), new CsvOptions { Delimiter = '"' }));
        Assert.ThrowsAny<ArgumentException>(() => new CsvReader(new MemoryStream(), new CsvOptions { Delimiter = '\n' }));
        Assert.ThrowsAny<ArgumentException>(() => new CsvReader(new MemoryStream(), new CsvOptions { BufferSize = 0 }));
        Assert.ThrowsAny<ArgumentException>(() => new CsvReader(new MemoryStream(), new CsvOptions { BufferSize = (1 << 24) + 1 }));
        Assert.ThrowsAny<ArgumentException>(() => new CsvReader(new MemoryStream(), new CsvOptions { MaxFieldLength = 0 }));
        Assert.ThrowsAny<ArgumentException>(() => new CsvWriter(new MemoryStream(), new CsvOptions { MaxRowLength = 0 }));
    }

    [Fact]
    public void TheExceptionKeepsItsMessageAndCause()
    {
        var cause = new InvalidOperationException("cause");
        Assert.Equal("custom", new CsvFormatException("custom").Message);
        Assert.Same(cause, new CsvFormatException("custom", cause).InnerException);
        Assert.Equal("csv_format", new CsvFormatException().Code);
        Assert.Equal("csv_format", new CsvFormatException("x", cause).Code);
        Assert.Equal(-1, new CsvFormatException("x").ByteOffset);
    }

    [Fact]
    public void LongNamesAreClippedInMessages()
    {
        var name = new string('n', 300);
        using var r = CsvReader.FromString(name + "\n1\n");
        Assert.True(r.Read());
        var ex = Assert.Throws<CsvFormatException>(() => r.Current.Get<int>(name + "x"));
        Assert.True(ex.Message.Length < 200);
    }

    [Fact]
    public void ReadmeExampleRuns()
    {
        using var reader = CsvReader.FromString("name,age\nAda,36\nGrace,45\n");
        var total = 0;
        while (reader.Read())
        {
            total += reader.Current.Get<int>("age");
        }
        Assert.Equal(81, total);
    }
}
