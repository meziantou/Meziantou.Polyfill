// group NumberPartialParsing
using System;
using System.Globalization;
using System.Text;

static partial class PolyfillExtensions_Decimal
{
    extension(decimal)
    {
        public static bool TryParsePartial(ReadOnlySpan<byte> utf8Text, NumberStyles style, IFormatProvider? provider, out decimal result, out int bytesConsumed)
        {
            var text = Encoding.UTF8.GetString(utf8Text.ToArray());
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindDecimal);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                if (decimal.TryParse(value, style, provider, out result))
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
