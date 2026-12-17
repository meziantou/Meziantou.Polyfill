// group NumberPartialParsing
using System;
using System.Globalization;

static partial class PolyfillExtensions_Decimal
{
    extension(decimal)
    {
        public static bool TryParsePartial(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out decimal result, out int charsConsumed)
        {
            var text = s.ToString();
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindDecimal);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                if (decimal.TryParse(value, style, provider, out result))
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
