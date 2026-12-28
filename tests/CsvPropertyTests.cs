using System.Text;
using FsCheck.Xunit;

namespace Trysac.ZeroAllocCsv.Tests;

public sealed class CsvPropertyTests
{
    private static readonly string[] Tokens = ["a", "b", " ", ",", "\"", "\r", "\n", "=", "\u00e9", "\U0001F600"];

    private static List<string[]> Table(int seed)
    {
        var state = ((uint)seed * 2654435761u) + 88172645u;
        int Next(int n)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (int)(state % (uint)n);
        }

        var rows = new List<string[]>();
        var rowCount = 1 + Next(5);
        for (var r = 0; r < rowCount; r++)
        {
            var fields = new string[1 + Next(4)];
            for (var f = 0; f < fields.Length; f++)
            {
                var sb = new StringBuilder();
                var tokens = Next(7);
                for (var t = 0; t < tokens; t++)
                {
                    sb.Append(Tokens[Next(Tokens.Length)]);
                }
                fields[f] = sb.ToString();
            }
            rows.Add(fields);
        }
        return rows;
    }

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
    public bool WritingThenReadingGivesTheSameFields(int seed)
    {
        var table = Table(seed);
        var text = TestData.Write(w =>
        {
            foreach (var row in table)
            {
                w.WriteRow(row);
            }
        });
        var options = new CsvOptions { HasHeader = false, AllowRagged = true, BufferSize = 1 + (Math.Abs(seed % 7)) };
        var expected = TestData.Dump(table);
        return expected == TestData.Dump(TestData.ReadText(text, options))
            && expected == TestData.Dump(Oracle(text));
    }
}
