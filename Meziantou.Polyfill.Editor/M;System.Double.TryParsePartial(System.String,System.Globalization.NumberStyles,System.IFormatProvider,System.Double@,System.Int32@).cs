// group NumberPartialParsing
using System;
using System.Globalization;

static partial class PolyfillExtensions_Double
{
    extension(double)
    {
        public static bool TryParsePartial(string? s, NumberStyles style, IFormatProvider? provider, out double result, out int charsConsumed)
        {
            if (s is null)
            {
                result = default;
                charsConsumed = 0;
                return false;
            }

            var text = s;
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindFloatingPoint);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                if (double.TryParse(value, style, provider, out result))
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
