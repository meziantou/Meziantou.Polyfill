// group NumberPartialParsing
using System;
using System.Globalization;
using System.Runtime.InteropServices;

static partial class PolyfillExtensions_NFloat
{
    extension(NFloat)
    {
        public static bool TryParsePartial(string? s, NumberStyles style, IFormatProvider? provider, out NFloat result, out int charsConsumed)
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
                bool parsed;
                if (IntPtr.Size == 8)
                {
                    parsed = double.TryParse(value, style, provider, out var parsedValue);
                    result = new NFloat(parsedValue);
                }
                else
                {
                    parsed = float.TryParse(value, style, provider, out var parsedValue);
                    result = new NFloat(parsedValue);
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
