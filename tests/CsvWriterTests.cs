using System.Text;
using Xunit;

namespace Trysac.ZeroAllocCsv.Tests;

public sealed class CsvWriterTests
{
    [Fact]
    public void QuotesOnlyWhenNeeded()
    {
        var text = TestData.Write(w => w.WriteRow("a b", "a,b", "a\"b", "x\ny", "r\rs", string.Empty, null));
        Assert.Equal("a b,\"a,b\",\"a\"\"b\",\"x\ny\",\"r\rs\",,\r\n", text);
    }

    [Fact]
    public void FormulasAreEscapedOnlyWhenAsked()
    {
        // EscapeFormulas = true puts a single quote before = + - @ ; it is off by default.
        Assert.Equal("=1+1,@x\r\n", TestData.Write(w => w.WriteRow("=1+1", "@x")));
        var on = new CsvOptions { EscapeFormulas = true };
        var text = TestData.Write(w => w.WriteRow("=1+1", "+2", "-3", "@x", "a=b", "=a,b", string.Empty), on);
        Assert.Equal("'=1+1,'+2,'-3,'@x,a=b,\"'=a,b\",\r\n", text);
    }

    [Fact]
    public void FieldLengthIsLimited()
    {
        var options = new CsvOptions { MaxFieldLength = 3 };
        var ex = Assert.Throws<CsvFormatException>(() => TestData.Write(w => w.WriteField("abcd"), options));
        Assert.Contains("field too long", ex.Message);
    }

    [Fact]
    public void EncodedFieldLengthIsLimitedSoWhatIsWrittenReadsBack()
    {
        // "a,b" is 3 chars but is written as "a,b" (5 chars), which CsvReader rejects at MaxFieldLength 3.
        var options = new CsvOptions { MaxFieldLength = 3 };
        var ex = Assert.Throws<CsvFormatException>(() => TestData.Write(w => w.WriteField("a,b"), options));
        Assert.Contains("field too long", ex.Message);
        // "a\"" encodes to 5 chars as well; the formula prefix adds one more.
        Assert.Throws<CsvFormatException>(() => TestData.Write(w => w.WriteField("a\""), options));
        var on = new CsvOptions { MaxFieldLength = 3, EscapeFormulas = true };
        Assert.Throws<CsvFormatException>(() => TestData.Write(w => w.WriteField("=ab"), on));
        // Unquoted, unescaped text of exactly MaxFieldLength is still accepted.
        Assert.Equal("abc", TestData.Write(w => w.WriteField("abc"), options));
    }

    [Fact]
    public void InvalidUtf16IsRejected()
    {
        using var ms = new MemoryStream();
        var w = new CsvWriter(ms, null, leaveOpen: true);
        w.WriteField("\udc00");
        Assert.Equal("invalid_utf16", Assert.Throws<CsvFormatException>(() => w.Flush()).Code);
        var w2 = new CsvWriter(ms, null, leaveOpen: true);
        w2.WriteField("\ud800");
        Assert.Throws<CsvFormatException>(() => w2.Dispose());
    }

    [Fact]
    public void LargeFieldsAndSurrogatePairsSurviveBufferBoundaries()
    {
        var text = new string('x', 4095) + "\U0001F600" + new string('y', 10_000);
        var written = TestData.Write(w =>
        {
            w.WriteRow(text, "z");
            w.Flush();
        });
        var rows = TestData.ReadText(written);
        Assert.Equal(text, rows[0][0]);
        Assert.Equal("z", rows[0][1]);
    }

    [Fact]
    public void OtherDelimiterAndLifecycle()
    {
        Assert.Equal("a;\"b;c\";d,e\r\n", TestData.Write(w => w.WriteRow("a", "b;c", "d,e"), new CsvOptions { Delimiter = ';' }));
        var ms = new MemoryStream();
        var w = new CsvWriter(ms);
        w.WriteField("a");
        w.EndRow();
        w.Dispose();
        w.Dispose();
        Assert.False(ms.CanWrite);
        Assert.Throws<ObjectDisposedException>(() => w.WriteField("b"));
        Assert.Throws<ObjectDisposedException>(() => w.EndRow());
        Assert.Throws<ObjectDisposedException>(() => w.Flush());
        Assert.Throws<ArgumentNullException>(() => new CsvWriter(null!));
        Assert.Throws<ArgumentException>(() => new CsvWriter(new MemoryStream(Array.Empty<byte>(), false)));
        Assert.Equal("\r\n", TestData.Write(w2 => w2.EndRow()));
        Assert.Equal("a\r\n", Encoding.UTF8.GetString(ms.ToArray()));
    }
}
