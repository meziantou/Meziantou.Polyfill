// group NumberPartialParsing
using System;
using System.Globalization;
using System.Text;

static partial class PolyfillExtensions_Int32
{
    extension(int)
    {
        public static bool TryParsePartial(ReadOnlySpan<byte> utf8Text, NumberStyles style, IFormatProvider? provider, out int result, out int bytesConsumed)
        {
            var text = Encoding.UTF8.GetString(utf8Text.ToArray());
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindInteger);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                if (int.TryParse(value, style, provider, out result))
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
