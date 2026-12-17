// group NumberPartialParsing
using System;
using System.Globalization;
using System.Text;

static partial class PolyfillExtensions_IntPtr
{
    extension(IntPtr)
    {
        public static bool TryParsePartial(ReadOnlySpan<byte> utf8Text, NumberStyles style, IFormatProvider? provider, out IntPtr result, out int bytesConsumed)
        {
            var text = Encoding.UTF8.GetString(utf8Text.ToArray());
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindInteger);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                bool parsed;
                if (IntPtr.Size == 8)
                {
                    parsed = long.TryParse(value, style, provider, out var parsedValue);
                    result = new IntPtr(parsedValue);
                }
                else
                {
                    parsed = int.TryParse(value, style, provider, out var parsedValue);
                    result = new IntPtr(parsedValue);
                }

                if (parsed)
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
