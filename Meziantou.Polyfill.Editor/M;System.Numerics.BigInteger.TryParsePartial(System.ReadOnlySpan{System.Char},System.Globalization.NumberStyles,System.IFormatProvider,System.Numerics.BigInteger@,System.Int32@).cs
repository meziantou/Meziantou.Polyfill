// group NumberPartialParsing
using System;
using System.Globalization;
using System.Numerics;

static partial class PolyfillExtensions_BigInteger
{
    extension(BigInteger)
    {
        public static bool TryParsePartial(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out BigInteger result, out int charsConsumed)
        {
            var text = s.ToString();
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
