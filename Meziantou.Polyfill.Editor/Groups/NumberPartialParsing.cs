using System;
using System.Globalization;

// Shared code of the TryParsePartial polyfills ("// group NumberPartialParsing").
// Computes the length of the number at the start of a string, following the scanning rules of the .NET runtime
// (System.Number.TryParseNumber), so the value can then be parsed by the type's TryParse method.
file static class NumberPartialParser
{
    public const int KindInteger = 0;
    public const int KindFloatingPoint = 1;
    public const int KindDecimal = 2;

    private const NumberStyles AllowBinarySpecifier = (NumberStyles)0x400;
    private const NumberStyles HexNumber = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | NumberStyles.AllowHexSpecifier;
    private const NumberStyles BinaryNumber = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | AllowBinarySpecifier;

    private const int StateSign = 0x0001;
    private const int StateParens = 0x0002;
    private const int StateDigits = 0x0004;
    private const int StateDecimal = 0x0010;
    private const int StateCurrency = 0x0020;

    // Returns the number of characters of the number at the start of s, or 0 if s does not start with a number
    public static int GetLength(string s, NumberStyles style, IFormatProvider? provider, int kind)
    {
        ValidateStyle(style, kind);

        var info = NumberFormatInfo.GetInstance(provider);
        if ((style & (NumberStyles.AllowHexSpecifier | AllowBinarySpecifier)) != 0)
            return GetHexOrBinaryLength(s, style);

        var length = GetNumberLength(s, style, info);
        if (length == 0 && kind == KindFloatingPoint)
        {
            length = GetSpecialValueLength(s, info);
        }

        return length;
    }

    private static void ValidateStyle(NumberStyles style, int kind)
    {
        if ((style & ~NumberStyles.Any) == 0)
            return;

        if ((style & ~(NumberStyles.Any | NumberStyles.AllowHexSpecifier | AllowBinarySpecifier)) != 0)
            throw new ArgumentException("An undefined NumberStyles value is being used.", nameof(style));

        if (kind != KindInteger)
            throw new ArgumentException("The number styles AllowHexSpecifier and AllowBinarySpecifier are not supported on floating point data types.", nameof(style));

        if ((style & ~HexNumber) != 0 && (style & ~BinaryNumber) != 0)
            throw new ArgumentException("With the AllowHexSpecifier or AllowBinarySpecifier bit set in the enum bit field, the only other valid bits that can be combined into the enum value must be a subset of those in HexNumber or BinaryNumber.", nameof(style));
    }

    private static int GetHexOrBinaryLength(string s, NumberStyles style)
    {
        var isHex = (style & NumberStyles.AllowHexSpecifier) != 0;
        var index = 0;
        if ((style & NumberStyles.AllowLeadingWhite) != 0)
        {
            while (index < s.Length && IsWhite(s[index]))
            {
                index++;
            }
        }

        var start = index;
        while (index < s.Length && (isHex ? IsHexDigit(s[index]) : s[index] is '0' or '1'))
        {
            index++;
        }

        if (index == start)
            return 0;

        if ((style & NumberStyles.AllowTrailingWhite) != 0)
        {
            while (index < s.Length && IsWhite(s[index]))
            {
                index++;
            }
        }

        return ConsumeTrailingNulls(s, index);
    }

    private static int GetNumberLength(string s, NumberStyles style, NumberFormatInfo info)
    {
        string? currencySymbol = null;
        string decimalSeparator;
        string groupSeparator;
        var parsingCurrency = false;
        if ((style & NumberStyles.AllowCurrencySymbol) != 0)
        {
            currencySymbol = info.CurrencySymbol;
            decimalSeparator = info.CurrencyDecimalSeparator;
            groupSeparator = info.CurrencyGroupSeparator;
            parsingCurrency = true;
        }
        else
        {
            decimalSeparator = info.NumberDecimalSeparator;
            groupSeparator = info.NumberGroupSeparator;
        }

        var state = 0;
        var index = 0;
        int next;

        // Leading white spaces, sign, parenthesis and currency symbol
        while (true)
        {
            var ch = CharAt(s, index);
            if (!IsWhite(ch) || (style & NumberStyles.AllowLeadingWhite) == 0 || ((state & StateSign) != 0 && (state & StateCurrency) == 0 && info.NumberNegativePattern != 2))
            {
                if ((style & NumberStyles.AllowLeadingSign) != 0 && (state & StateSign) == 0 && (next = MatchSign(s, index, info)) >= 0)
                {
                    state |= StateSign;
                    index = next;
                    continue;
                }

                if (ch == '(' && (style & NumberStyles.AllowParentheses) != 0 && (state & StateSign) == 0)
                {
                    state |= StateSign | StateParens;
                    index++;
                    continue;
                }

                if (currencySymbol is not null && (next = MatchChars(s, index, currencySymbol)) >= 0)
                {
                    state |= StateCurrency;
                    currencySymbol = null;
                    index = next;
                    continue;
                }

                break;
            }

            index++;
        }

        // Digits, decimal separator and group separators
        while (true)
        {
            var ch = CharAt(s, index);
            if (IsDigit(ch))
            {
                state |= StateDigits;
                index++;
                continue;
            }

            if ((style & NumberStyles.AllowDecimalPoint) != 0 && (state & StateDecimal) == 0)
            {
                next = MatchChars(s, index, decimalSeparator);
                if (next < 0 && parsingCurrency && (state & StateCurrency) == 0)
                {
                    next = MatchChars(s, index, info.NumberDecimalSeparator);
                }

                if (next >= 0)
                {
                    state |= StateDecimal;
                    index = next;
                    continue;
                }
            }

            if ((style & NumberStyles.AllowThousands) != 0 && (state & StateDigits) != 0 && (state & StateDecimal) == 0)
            {
                next = MatchChars(s, index, groupSeparator);
                if (next < 0 && parsingCurrency && (state & StateCurrency) == 0)
                {
                    next = MatchChars(s, index, info.NumberGroupSeparator);
                }

                if (next >= 0)
                {
                    index = next;
                    continue;
                }
            }

            break;
        }

        if ((state & StateDigits) == 0)
            return 0;

        // Exponent. An incomplete exponent ("1e", "1e+") is not part of the number.
        if ((CharAt(s, index) is 'e' or 'E') && (style & NumberStyles.AllowExponent) != 0)
        {
            var exponentIndex = index + 1;
            next = MatchSign(s, exponentIndex, info);
            if (next >= 0)
            {
                exponentIndex = next;
            }

            if (IsDigit(CharAt(s, exponentIndex)))
            {
                while (IsDigit(CharAt(s, exponentIndex)))
                {
                    exponentIndex++;
                }

                index = exponentIndex;
            }
        }

        // Trailing white spaces, sign, parenthesis and currency symbol
        while (true)
        {
            var ch = CharAt(s, index);
            if (!IsWhite(ch) || (style & NumberStyles.AllowTrailingWhite) == 0)
            {
                if ((style & NumberStyles.AllowTrailingSign) != 0 && (state & StateSign) == 0 && (next = MatchSign(s, index, info)) >= 0)
                {
                    state |= StateSign;
                    index = next;
                    continue;
                }

                if (ch == ')' && (state & StateParens) != 0)
                {
                    state &= ~StateParens;
                    index++;
                    continue;
                }

                if (currencySymbol is not null && (next = MatchChars(s, index, currencySymbol)) >= 0)
                {
                    currencySymbol = null;
                    index = next;
                    continue;
                }

                break;
            }

            index++;
        }

        if ((state & StateParens) != 0)
            return 0;

        return ConsumeTrailingNulls(s, index);
    }

    private static int GetSpecialValueLength(string s, NumberFormatInfo info)
    {
        var start = 0;
        while (start < s.Length && char.IsWhiteSpace(s[start]))
        {
            start++;
        }

        int length;
        if ((length = MatchSpecialValue(s, start, info.PositiveInfinitySymbol)) > 0 ||
            (length = MatchSpecialValue(s, start, info.NegativeInfinitySymbol)) > 0 ||
            (length = MatchSpecialValue(s, start, info.NaNSymbol)) > 0)
        {
            return length;
        }

        if (StartsWithOrdinalIgnoreCase(s, start, info.PositiveSign))
        {
            var candidate = start + info.PositiveSign.Length;
            if ((length = MatchSpecialValue(s, candidate, info.PositiveInfinitySymbol)) > 0 ||
                (length = MatchSpecialValue(s, candidate, info.NaNSymbol)) > 0)
            {
                return length;
            }

            return 0;
        }

        if (StartsWithOrdinalIgnoreCase(s, start, info.NegativeSign))
        {
            if ((length = MatchSpecialValue(s, start + info.NegativeSign.Length, info.NaNSymbol)) > 0)
                return length;

            if (AllowHyphenDuringParsing(info) && CharAt(s, start) == '-' && (length = MatchSpecialValue(s, start + 1, info.NaNSymbol)) > 0)
                return length;
        }

        return 0;
    }

    private static int MatchSpecialValue(string s, int index, string symbol)
    {
        if (string.IsNullOrEmpty(symbol) || !StartsWithOrdinalIgnoreCase(s, index, symbol))
            return 0;

        index += symbol.Length;
        while (index < s.Length && char.IsWhiteSpace(s[index]))
        {
            index++;
        }

        return index;
    }

    private static bool StartsWithOrdinalIgnoreCase(string s, int index, string value)
    {
        return value.Length <= s.Length - index && string.Compare(s, index, value, 0, value.Length, StringComparison.OrdinalIgnoreCase) == 0;
    }

    // Returns the index after the sign, or -1 if there is no sign at the index
    private static int MatchSign(string s, int index, NumberFormatInfo info)
    {
        var positiveSign = info.PositiveSign;
        var negativeSign = info.NegativeSign;
        if (positiveSign == "+" && negativeSign == "-")
            return CharAt(s, index) is '+' or '-' ? index + 1 : -1;

        var positive = MatchChars(s, index, positiveSign);
        if (positive >= 0 && positiveSign.Length >= negativeSign.Length)
            return positive;

        var negative = MatchChars(s, index, negativeSign);
        if (negative < 0 && AllowHyphenDuringParsing(info) && CharAt(s, index) == '-')
        {
            negative = index + 1;
        }

        if (positive < 0)
            return negative;

        if (negative < 0 || positive >= negative)
            return positive;

        return negative;
    }

    // Returns the index after the value, or -1 if the value is not at the index
    private static int MatchChars(string s, int index, string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > s.Length - index)
            return -1;

        for (var i = 0; i < value.Length; i++)
        {
            var c = s[index + i];
            var expected = value[i];
            if (c != expected && NormalizeSpaceReplacingChar(c) != NormalizeSpaceReplacingChar(expected))
                return -1;
        }

        return index + value.Length;
    }

    private static bool AllowHyphenDuringParsing(NumberFormatInfo info)
    {
        return info.NegativeSign is "‒" or "⁻" or "₋" or "−" or "➖" or "﹣" or "－";
    }

    private static int ConsumeTrailingNulls(string s, int index)
    {
        while (index < s.Length && s[index] == '\0')
        {
            index++;
        }

        return index;
    }

    private static char CharAt(string s, int index) => index < s.Length ? s[index] : '\0';

    private static char NormalizeSpaceReplacingChar(char c) => c is ' ' or ' ' ? ' ' : c;

    private static bool IsWhite(char c) => c == ' ' || (c >= '\t' && c <= '\r');

    private static bool IsDigit(char c) => c >= '0' && c <= '9';

    private static bool IsHexDigit(char c) => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
}
