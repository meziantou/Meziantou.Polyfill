// group NumberPartialParsing
using System;
using System.Globalization;

static partial class PolyfillExtensions_Int128
{
    extension(Int128)
    {
        public static bool TryParsePartial(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out Int128 result, out int charsConsumed)
        {
            var text = s.ToString();
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindInteger);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                if (Int128.TryParse(value, style, provider, out result))
                {
                    charsConsumed = length;
                    return true;
                }
            }

            result = default;
            charsConsumed = 0;
            return false;
        }
    }
}
