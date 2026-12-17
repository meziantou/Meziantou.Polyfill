// group NumberPartialParsing
using System;
using System.Globalization;
using System.Text;

static partial class PolyfillExtensions_Single
{
    extension(float)
    {
        public static bool TryParsePartial(ReadOnlySpan<byte> utf8Text, NumberStyles style, IFormatProvider? provider, out float result, out int bytesConsumed)
        {
            var text = Encoding.UTF8.GetString(utf8Text.ToArray());
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindFloatingPoint);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                if (float.TryParse(value, style, provider, out result))
                {
                    bytesConsumed = Encoding.UTF8.GetByteCount(value);
                    return true;
                }
            }

            result = default;
            bytesConsumed = 0;
            return false;
        }
    }
}
