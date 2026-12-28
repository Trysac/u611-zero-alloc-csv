using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Trysac.ZeroAllocCsv;

internal static class CsvValue
{
    internal static bool TryParse<T>(ReadOnlySpan<char> text, [MaybeNullWhen(false)] out T value)
        where T : ISpanParsable<T>
    {
        var culture = CultureInfo.InvariantCulture;

        // Floating point types accept thousands separators by default, so "1,5" would read as 15.
        if (typeof(T) == typeof(double))
        {
            var ok = double.TryParse(text, NumberStyles.Float, culture, out var d);
            value = Unsafe.As<double, T>(ref d);
            return ok;
        }
        if (typeof(T) == typeof(float))
        {
            var ok = float.TryParse(text, NumberStyles.Float, culture, out var f);
            value = Unsafe.As<float, T>(ref f);
            return ok;
        }
        if (typeof(T) == typeof(Half))
        {
            var ok = Half.TryParse(text, NumberStyles.Float, culture, out var h);
            value = Unsafe.As<Half, T>(ref h);
            return ok;
        }
        if (typeof(T) == typeof(decimal))
        {
            var ok = decimal.TryParse(text, NumberStyles.Float, culture, out var m);
            value = Unsafe.As<decimal, T>(ref m);
            return ok;
        }
        return T.TryParse(text, culture, out value);
    }
}
