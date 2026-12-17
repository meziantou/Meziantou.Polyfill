using System.Globalization;
using System.Numerics;
using System.Text;
using Xunit;

namespace Meziantou.Polyfill.Tests;

public class TryParsePartialTests
{
    [Theory]
    [InlineData("123abc", NumberStyles.Integer, true, 123, 3)]
    [InlineData("123", NumberStyles.Integer, true, 123, 3)]
    [InlineData("  42  x", NumberStyles.Integer, true, 42, 6)]
    [InlineData("12 ", NumberStyles.None, true, 12, 2)]
    [InlineData(" 12", NumberStyles.None, false, 0, 0)]
    [InlineData("-7", NumberStyles.Integer, true, -7, 2)]
    [InlineData("+5", NumberStyles.Integer, true, 5, 2)]
    [InlineData("-", NumberStyles.Integer, false, 0, 0)]
    [InlineData("- 1", NumberStyles.Integer, false, 0, 0)]
    [InlineData("abc", NumberStyles.Integer, false, 0, 0)]
    [InlineData("", NumberStyles.Integer, false, 0, 0)]
    [InlineData("2147483647z", NumberStyles.Integer, true, int.MaxValue, 10)]
    [InlineData("2147483648z", NumberStyles.Integer, false, 0, 0)]
    [InlineData("1,2", NumberStyles.Integer, true, 1, 1)]
    [InlineData("1,2", NumberStyles.Number, true, 12, 3)]
    [InlineData("1.5", NumberStyles.Number, false, 0, 0)]
    [InlineData("1.0", NumberStyles.Number, true, 1, 3)]
    [InlineData("1.", NumberStyles.Number, true, 1, 2)]
    [InlineData("(5)x", NumberStyles.Any, true, -5, 3)]
    [InlineData("(5x", NumberStyles.Any, false, 0, 0)]
    [InlineData("5-x", NumberStyles.Any, true, -5, 2)]
    [InlineData("1e3x", NumberStyles.Float, true, 1000, 3)]
    [InlineData("1ex", NumberStyles.Float, true, 1, 1)]
    [InlineData("1e+x", NumberStyles.Float, true, 1, 1)]
    [InlineData("12\0\0x", NumberStyles.Integer, true, 12, 4)]
    [InlineData("ffz", NumberStyles.HexNumber, true, 255, 2)]
    [InlineData(" ff z", NumberStyles.HexNumber, true, 255, 4)]
    [InlineData("zz", NumberStyles.HexNumber, false, 0, 0)]
    [InlineData("ffffffffff", NumberStyles.HexNumber, false, 0, 0)]
    public void Int32_TryParsePartial(string input, NumberStyles style, bool expectedSuccess, int expectedValue, int expectedConsumed)
    {
        Assert.Equal(expectedSuccess, int.TryParsePartial(input, style, CultureInfo.InvariantCulture, out var result1, out var consumed1));
        Assert.Equal(expectedValue, result1);
        Assert.Equal(expectedConsumed, consumed1);

        Assert.Equal(expectedSuccess, int.TryParsePartial(input.AsSpan(), style, CultureInfo.InvariantCulture, out var result2, out var consumed2));
        Assert.Equal(expectedValue, result2);
        Assert.Equal(expectedConsumed, consumed2);

        Assert.Equal(expectedSuccess, int.TryParsePartial(Encoding.UTF8.GetBytes(input).AsSpan(), style, CultureInfo.InvariantCulture, out var result3, out var consumed3));
        Assert.Equal(expectedValue, result3);
        Assert.Equal(expectedConsumed, consumed3);
    }

#if NET8_0_OR_GREATER
    [Fact]
    public void Int32_TryParsePartial_Binary()
    {
        Assert.True(int.TryParsePartial("101z", NumberStyles.AllowBinarySpecifier, CultureInfo.InvariantCulture, out var result, out var consumed));
        Assert.Equal(5, result);
        Assert.Equal(3, consumed);
    }
#endif

    [Fact]
    public void Int32_TryParsePartial_Null()
    {
        Assert.False(int.TryParsePartial((string?)null, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result, out var consumed));
        Assert.Equal(0, result);
        Assert.Equal(0, consumed);
    }

    [Fact]
    public void Int32_TryParsePartial_InvalidStyle()
    {
        Assert.Throws<ArgumentException>(() => int.TryParsePartial("1", (NumberStyles)0x10000, CultureInfo.InvariantCulture, out _, out _));
        Assert.Throws<ArgumentException>(() => int.TryParsePartial("1", NumberStyles.AllowHexSpecifier | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _, out _));
        Assert.Throws<ArgumentException>(() => double.TryParsePartial("1", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _, out _));
        Assert.Throws<ArgumentException>(() => decimal.TryParsePartial("1", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _, out _));
    }

    [Fact]
    public void Int32_TryParsePartial_Utf8_NonAsciiCurrencySymbol()
    {
        var format = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        format.CurrencySymbol = "€";

        Assert.True(int.TryParsePartial("€12x", NumberStyles.Currency, format, out var result1, out var consumed1));
        Assert.Equal(12, result1);
        Assert.Equal(3, consumed1);

        Assert.True(int.TryParsePartial(Encoding.UTF8.GetBytes("€12x").AsSpan(), NumberStyles.Currency, format, out var result2, out var consumed2));
        Assert.Equal(12, result2);
        Assert.Equal(5, consumed2);
    }

    [Fact]
    public void Int32_TryParsePartial_CultureSpecificSeparators()
    {
        var format = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        format.NumberDecimalSeparator = ",";
        format.NumberGroupSeparator = "\u00A0";

        // A regular space matches a non-breaking space group separator
        Assert.True(decimal.TryParsePartial("1 234,5x", NumberStyles.Number, format, out var result, out var consumed));
        Assert.Equal(1234.5m, result);
        Assert.Equal(7, consumed);
    }

    [Theory]
    [InlineData("1.5x", NumberStyles.Float, true, 1.5, 3)]
    [InlineData(".5x", NumberStyles.Float, true, 0.5, 2)]
    [InlineData(".x", NumberStyles.Float, false, 0, 0)]
    [InlineData("1e5x", NumberStyles.Float, true, 100000, 3)]
    [InlineData("1ex", NumberStyles.Float, true, 1, 1)]
    [InlineData("-2.5e-1;", NumberStyles.Float, true, -0.25, 7)]
    [InlineData(" 1,234.5e3q", NumberStyles.Float | NumberStyles.AllowThousands, true, 1234500, 10)]
    [InlineData("2147483648z", NumberStyles.Float, true, 2147483648, 10)]
    [InlineData("abc", NumberStyles.Float, false, 0, 0)]
    public void Double_TryParsePartial(string input, NumberStyles style, bool expectedSuccess, double expectedValue, int expectedConsumed)
    {
        Assert.Equal(expectedSuccess, double.TryParsePartial(input, style, CultureInfo.InvariantCulture, out var result1, out var consumed1));
        Assert.Equal(expectedValue, result1);
        Assert.Equal(expectedConsumed, consumed1);

        Assert.Equal(expectedSuccess, double.TryParsePartial(input.AsSpan(), style, CultureInfo.InvariantCulture, out var result2, out var consumed2));
        Assert.Equal(expectedValue, result2);
        Assert.Equal(expectedConsumed, consumed2);

        Assert.Equal(expectedSuccess, double.TryParsePartial(Encoding.UTF8.GetBytes(input).AsSpan(), style, CultureInfo.InvariantCulture, out var result3, out var consumed3));
        Assert.Equal(expectedValue, result3);
        Assert.Equal(expectedConsumed, consumed3);
    }

    [Theory]
    [InlineData("NaNx", double.NaN, 3)]
    [InlineData("NaN  x", double.NaN, 5)]
    [InlineData("Infinityx", double.PositiveInfinity, 8)]
    [InlineData("-Infinity", double.NegativeInfinity, 9)]
    public void Double_TryParsePartial_SpecialValues(string input, double expectedValue, int expectedConsumed)
    {
        Assert.True(double.TryParsePartial(input, NumberStyles.Float, CultureInfo.InvariantCulture, out var result, out var consumed));
        Assert.Equal(expectedValue, result);
        Assert.Equal(expectedConsumed, consumed);
    }

#if NETCOREAPP3_0_OR_GREATER
    [Fact]
    public void Double_TryParsePartial_Overflow()
    {
        // .NET Core 3.0+ returns infinity for values out of range
        Assert.True(double.TryParsePartial("1e999x", NumberStyles.Float, CultureInfo.InvariantCulture, out var result, out var consumed));
        Assert.Equal(double.PositiveInfinity, result);
        Assert.Equal(5, consumed);
    }
#endif

    [Theory]
    [InlineData("1.5x", NumberStyles.Number, true, "1.5", 3)]
    [InlineData("-12.25;", NumberStyles.Number, true, "-12.25", 6)]
    [InlineData("1e99999x", NumberStyles.Float, false, "0", 0)]
    public void Decimal_TryParsePartial(string input, NumberStyles style, bool expectedSuccess, string expectedValue, int expectedConsumed)
    {
        var expected = decimal.Parse(expectedValue, CultureInfo.InvariantCulture);
        Assert.Equal(expectedSuccess, decimal.TryParsePartial(input, style, CultureInfo.InvariantCulture, out var result1, out var consumed1));
        Assert.Equal(expected, result1);
        Assert.Equal(expectedConsumed, consumed1);

        Assert.Equal(expectedSuccess, decimal.TryParsePartial(input.AsSpan(), style, CultureInfo.InvariantCulture, out var result2, out var consumed2));
        Assert.Equal(expected, result2);
        Assert.Equal(expectedConsumed, consumed2);

        Assert.Equal(expectedSuccess, decimal.TryParsePartial(Encoding.UTF8.GetBytes(input).AsSpan(), style, CultureInfo.InvariantCulture, out var result3, out var consumed3));
        Assert.Equal(expected, result3);
        Assert.Equal(expectedConsumed, consumed3);
    }

    [Fact]
    public void AllTypes_TryParsePartial()
    {
        var provider = CultureInfo.InvariantCulture;
        var utf8 = Encoding.UTF8.GetBytes("12x");

        AssertPartial(byte.TryParsePartial("12x", NumberStyles.Integer, provider, out var byteValue, out var consumed), (byte)12, byteValue, consumed);
        AssertPartial(byte.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out byteValue, out consumed), (byte)12, byteValue, consumed);
        AssertPartial(byte.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out byteValue, out consumed), (byte)12, byteValue, consumed);
        Assert.False(byte.TryParsePartial("256x", NumberStyles.Integer, provider, out _, out _));

        AssertPartial(sbyte.TryParsePartial("12x", NumberStyles.Integer, provider, out var sbyteValue, out consumed), (sbyte)12, sbyteValue, consumed);
        AssertPartial(sbyte.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out sbyteValue, out consumed), (sbyte)12, sbyteValue, consumed);
        AssertPartial(sbyte.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out sbyteValue, out consumed), (sbyte)12, sbyteValue, consumed);
        Assert.False(sbyte.TryParsePartial("-129x", NumberStyles.Integer, provider, out _, out _));

        AssertPartial(short.TryParsePartial("12x", NumberStyles.Integer, provider, out var shortValue, out consumed), (short)12, shortValue, consumed);
        AssertPartial(short.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out shortValue, out consumed), (short)12, shortValue, consumed);
        AssertPartial(short.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out shortValue, out consumed), (short)12, shortValue, consumed);

        AssertPartial(ushort.TryParsePartial("12x", NumberStyles.Integer, provider, out var ushortValue, out consumed), (ushort)12, ushortValue, consumed);
        AssertPartial(ushort.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out ushortValue, out consumed), (ushort)12, ushortValue, consumed);
        AssertPartial(ushort.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out ushortValue, out consumed), (ushort)12, ushortValue, consumed);

        AssertPartial(uint.TryParsePartial("12x", NumberStyles.Integer, provider, out var uintValue, out consumed), 12u, uintValue, consumed);
        AssertPartial(uint.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out uintValue, out consumed), 12u, uintValue, consumed);
        AssertPartial(uint.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out uintValue, out consumed), 12u, uintValue, consumed);
        Assert.False(uint.TryParsePartial("-1x", NumberStyles.Integer, provider, out _, out _));

        AssertPartial(long.TryParsePartial("12x", NumberStyles.Integer, provider, out var longValue, out consumed), 12L, longValue, consumed);
        AssertPartial(long.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out longValue, out consumed), 12L, longValue, consumed);
        AssertPartial(long.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out longValue, out consumed), 12L, longValue, consumed);

        AssertPartial(ulong.TryParsePartial("12x", NumberStyles.Integer, provider, out var ulongValue, out consumed), 12uL, ulongValue, consumed);
        AssertPartial(ulong.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out ulongValue, out consumed), 12uL, ulongValue, consumed);
        AssertPartial(ulong.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out ulongValue, out consumed), 12uL, ulongValue, consumed);

        AssertPartial(IntPtr.TryParsePartial("-12x", NumberStyles.Integer, provider, out var intPtrValue, out consumed), new IntPtr(-12), intPtrValue, consumed, expectedConsumed: 3);
        AssertPartial(IntPtr.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out intPtrValue, out consumed), new IntPtr(12), intPtrValue, consumed);
        AssertPartial(IntPtr.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out intPtrValue, out consumed), new IntPtr(12), intPtrValue, consumed);

        AssertPartial(UIntPtr.TryParsePartial("12x", NumberStyles.Integer, provider, out var uintPtrValue, out consumed), new UIntPtr(12u), uintPtrValue, consumed);
        AssertPartial(UIntPtr.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out uintPtrValue, out consumed), new UIntPtr(12u), uintPtrValue, consumed);
        AssertPartial(UIntPtr.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out uintPtrValue, out consumed), new UIntPtr(12u), uintPtrValue, consumed);

        AssertPartial(float.TryParsePartial("12x", NumberStyles.Float, provider, out var floatValue, out consumed), 12f, floatValue, consumed);
        AssertPartial(float.TryParsePartial("12x".AsSpan(), NumberStyles.Float, provider, out floatValue, out consumed), 12f, floatValue, consumed);
        AssertPartial(float.TryParsePartial(utf8.AsSpan(), NumberStyles.Float, provider, out floatValue, out consumed), 12f, floatValue, consumed);

        AssertPartial(BigInteger.TryParsePartial("12x", NumberStyles.Integer, provider, out var bigIntegerValue, out consumed), new BigInteger(12), bigIntegerValue, consumed);
        AssertPartial(BigInteger.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out bigIntegerValue, out consumed), new BigInteger(12), bigIntegerValue, consumed);
        AssertPartial(BigInteger.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out bigIntegerValue, out consumed), new BigInteger(12), bigIntegerValue, consumed);
        AssertPartial(BigInteger.TryParsePartial("123456789012345678901234567890x", NumberStyles.Integer, provider, out bigIntegerValue, out consumed), BigInteger.Parse("123456789012345678901234567890", provider), bigIntegerValue, consumed, expectedConsumed: 30);

#if NET5_0_OR_GREATER
        AssertPartial(Half.TryParsePartial("12x", NumberStyles.Float, provider, out var halfValue, out consumed), (Half)12, halfValue, consumed);
        AssertPartial(Half.TryParsePartial("12x".AsSpan(), NumberStyles.Float, provider, out halfValue, out consumed), (Half)12, halfValue, consumed);
        AssertPartial(Half.TryParsePartial(utf8.AsSpan(), NumberStyles.Float, provider, out halfValue, out consumed), (Half)12, halfValue, consumed);
#endif

#if NET7_0_OR_GREATER
        AssertPartial(Int128.TryParsePartial("12x", NumberStyles.Integer, provider, out var int128Value, out consumed), (Int128)12, int128Value, consumed);
        AssertPartial(Int128.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out int128Value, out consumed), (Int128)12, int128Value, consumed);
        AssertPartial(Int128.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out int128Value, out consumed), (Int128)12, int128Value, consumed);

        AssertPartial(UInt128.TryParsePartial("12x", NumberStyles.Integer, provider, out var uint128Value, out consumed), (UInt128)12, uint128Value, consumed);
        AssertPartial(UInt128.TryParsePartial("12x".AsSpan(), NumberStyles.Integer, provider, out uint128Value, out consumed), (UInt128)12, uint128Value, consumed);
        AssertPartial(UInt128.TryParsePartial(utf8.AsSpan(), NumberStyles.Integer, provider, out uint128Value, out consumed), (UInt128)12, uint128Value, consumed);

        AssertPartial(System.Runtime.InteropServices.NFloat.TryParsePartial("12.5x", NumberStyles.Float, provider, out var nfloatValue, out consumed), new System.Runtime.InteropServices.NFloat(12.5), nfloatValue, consumed, expectedConsumed: 4);
        AssertPartial(System.Runtime.InteropServices.NFloat.TryParsePartial("12x".AsSpan(), NumberStyles.Float, provider, out nfloatValue, out consumed), new System.Runtime.InteropServices.NFloat(12), nfloatValue, consumed);
        AssertPartial(System.Runtime.InteropServices.NFloat.TryParsePartial(utf8.AsSpan(), NumberStyles.Float, provider, out nfloatValue, out consumed), new System.Runtime.InteropServices.NFloat(12), nfloatValue, consumed);
#endif
    }

    private static void AssertPartial<T>(bool success, T expected, T actual, int consumed, int expectedConsumed = 2)
    {
        Assert.True(success);
        Assert.Equal(expected, actual);
        Assert.Equal(expectedConsumed, consumed);
    }
}
