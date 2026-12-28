using System.Text;
using FsCheck;
using FsCheck.Xunit;

namespace Trysac.ZeroAllocCsv.Tests;

public sealed class CsvPropertyTests
{
    // Single UTF-16 code units only: arbitrary strings can hold lone surrogates, which the writer rejects.
    private static readonly char[] Alphabet = ['a', 'b', ' ', ',', '"', '\r', '\n', '=', '-', '@', '\u00e9', '\u4e2d'];

    /// <summary>Maps FsCheck-generated strings onto the alphabet, keeping FsCheck's shrinking of tables.</summary>
    private static string Sanitize(string s) =>
        new(s.Select(c => Alphabet[c % Alphabet.Length]).ToArray());

    private static List<string[]> Table(NonEmptyArray<NonEmptyArray<string>> input) =>
        input.Get.Select(row => row.Get.Select(Sanitize).ToArray()).ToList();

    /// <summary>A simple, obviously correct parser over strings.</summary>
    private static List<string[]> Oracle(string s)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var any = false;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < s.Length && s[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                quoted = true;
                any = true;
            }
            else if (c == ',')
            {
                row.Add(field.ToString());
                field.Clear();
                any = true;
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < s.Length && s[i + 1] == '\n')
                {
                    i++;
                }
                row.Add(field.ToString());
                rows.Add(row.ToArray());
                row.Clear();
                field.Clear();
                any = false;
            }
            else
            {
                field.Append(c);
                any = true;
            }
        }
        if (any)
        {
            row.Add(field.ToString());
            rows.Add(row.ToArray());
        }
        return rows;
    }

    [Property(MaxTest = 500)]
    public bool WritingThenReadingGivesTheSameFields(NonEmptyArray<NonEmptyArray<string>> input)
    {
        var table = Table(input);
        var text = TestData.Write(w =>
        {
            foreach (var row in table)
            {
                w.WriteRow(row);
            }
        });
        var options = new CsvOptions { HasHeader = false, AllowRagged = true, BufferSize = 1 + (text.Length % 7) };
        var expected = TestData.Dump(table);
        return expected == TestData.Dump(TestData.ReadText(text, options))
            && expected == TestData.Dump(Oracle(text));
    }
}
