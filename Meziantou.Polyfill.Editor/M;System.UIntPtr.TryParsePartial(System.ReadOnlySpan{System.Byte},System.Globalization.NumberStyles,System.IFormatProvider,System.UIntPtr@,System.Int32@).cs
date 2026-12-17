// group NumberPartialParsing
using System;
using System.Globalization;
using System.Text;

static partial class PolyfillExtensions_UIntPtr
{
    extension(UIntPtr)
    {
        public static bool TryParsePartial(ReadOnlySpan<byte> utf8Text, NumberStyles style, IFormatProvider? provider, out UIntPtr result, out int bytesConsumed)
        {
            var text = Encoding.UTF8.GetString(utf8Text.ToArray());
            var length = NumberPartialParser.GetLength(text, style, provider, NumberPartialParser.KindInteger);
            if (length > 0)
            {
                var value = text.Substring(0, length);
                bool parsed;
                if (IntPtr.Size == 8)
                {
                    parsed = ulong.TryParse(value, style, provider, out var parsedValue);
                    result = new UIntPtr(parsedValue);
                }
                else
                {
                    parsed = uint.TryParse(value, style, provider, out var parsedValue);
                    result = new UIntPtr(parsedValue);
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
