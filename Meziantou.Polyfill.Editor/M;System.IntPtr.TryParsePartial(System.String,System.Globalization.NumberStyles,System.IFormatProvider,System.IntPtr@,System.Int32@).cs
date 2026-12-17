// group NumberPartialParsing
using System;
using System.Globalization;

static partial class PolyfillExtensions_IntPtr
{
    extension(IntPtr)
    {
        public static bool TryParsePartial(string? s, NumberStyles style, IFormatProvider? provider, out IntPtr result, out int charsConsumed)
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
