// group NumberPartialParsing
using System;
using System.Globalization;
using System.Numerics;

static partial class PolyfillExtensions_BigInteger
{
    extension(BigInteger)
    {
        public static bool TryParsePartial(string? s, NumberStyles style, IFormatProvider? provider, out BigInteger result, out int charsConsumed)
        {
            if (s is null)
            {
                result = default;
                charsConsumed = 0;
                return false;
            }

            var text = s;
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindInteger);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                if (BigInteger.TryParse(value, style, provider, out result))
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
