// Copyright (c) clast-project. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using Clast.DatabaseDecimal.Arithmetic;
using Clast.DatabaseDecimal.Values;
using Xunit;

namespace Clast.DatabaseDecimal.Tests;

/// <summary>
/// The 128- and 256-bit span checks (<see cref="DecimalRange.IndexOfOutOfRange(ReadOnlySpan{Int128}, DecimalType)"/>,
/// <see cref="DecimalRange.WriteOutOfRangeMask(ReadOnlySpan{Int128}, DecimalType, Span{ulong})"/> and
/// <c>Validate</c>) pinned to the scalar <see cref="DecimalRange.IsInRange(Int128, DecimalType)"/>
/// at every precision, around the bound and around each limb boundary of it.
/// </summary>
/// <remarks>
/// Written for #11. <c>Validate</c> screens each element's top limb (Int128
/// p20-38, Int256 p58-76) or the sign extension of its top two limbs (Int128
/// p19, Int256 p39-57) with SIMD before the full comparison; the candidates sit exactly where an
/// off-by-one in a limb threshold would let an out-of-range value through, and
/// the layouts put the offender in both the vector body and the partial last vector.
/// </remarks>
public class WideRangeCheckTests
{
    // (length, offender index) pairs, for Vector<long>.Count of 2, 4 or 8.
    // Int128 (2 words): 1 element is below one vector for 4 and 8 lanes;
    // 2 elements fill one 4-lane vector exactly; 70 of 71 (142 words) is
    // reached only by the overlapping last vector for 4 and 8 lanes.
    // Int256 (4 words): with 2 lanes each element spans two vectors, and only
    // the second is screened; with 4 lanes each element is one vector; with 8,
    // 70 of 71 is again in the overlapping last vector. Index 0 is always in
    // the vector body. Lengths past 64 put the offender's mask bit outside
    // word 0.
    private static readonly (int Length, int Offender)[] Layouts =
        { (1, 0), (2, 0), (2, 1), (70, 0), (70, 67), (71, 70) };

    public static IEnumerable<object[]> Precisions128() =>
        Enumerable.Range(1, DecimalType.MaxPrecision128).Select(p => new object[] { p });

    public static IEnumerable<object[]> Precisions256() =>
        Enumerable.Range(1, DecimalType.MaxPrecision256).Select(p => new object[] { p });

    [Theory]
    [MemberData(nameof(Precisions128))]
    public void Int128_SpanChecksAgreeWithScalar(int precision)
    {
        var type = DecimalType.Numeric(precision, 0);
        foreach (Int128 value in Candidates128(PowersOf10.Int128[precision]))
        {
            bool inRange = DecimalRange.IsInRange(value, type);
            foreach (var (length, offender) in Layouts)
            {
                var values = new Int128[length];
                values[offender] = value;

                Assert.Equal(inRange ? -1 : offender, DecimalRange.IndexOfOutOfRange(values, type));

                var mask = new ulong[DecimalRange.MaskWordCount(length)];
                Assert.Equal(inRange ? 0 : 1, DecimalRange.WriteOutOfRangeMask(values, type, mask));
                Assert.Equal(!inRange, (mask[offender >> 6] & (1UL << (offender & 63))) != 0);

                if (inRange) DecimalRange.Validate(values, type);
                else Assert.Throws<OverflowException>(() => DecimalRange.Validate(values, type));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Precisions256))]
    public void Int256_SpanChecksAgreeWithScalar(int precision)
    {
        var type = DecimalType.Numeric(precision, 0);
        foreach (Int256 value in Candidates256(PowersOf10.Int256Values[precision]))
        {
            bool inRange = DecimalRange.IsInRange(value, type);
            foreach (var (length, offender) in Layouts)
            {
                var values = new Int256[length];
                values[offender] = value;

                Assert.Equal(inRange ? -1 : offender, DecimalRange.IndexOfOutOfRange(values, type));

                var mask = new ulong[DecimalRange.MaskWordCount(length)];
                Assert.Equal(inRange ? 0 : 1, DecimalRange.WriteOutOfRangeMask(values, type, mask));
                Assert.Equal(!inRange, (mask[offender >> 6] & (1UL << (offender & 63))) != 0);

                if (inRange) DecimalRange.Validate(values, type);
                else Assert.Throws<OverflowException>(() => DecimalRange.Validate(values, type));
            }
        }
    }

    [Fact]
    public void IndexOfOutOfRange_ReportsTheFirstOffender()
    {
        var t38 = DecimalType.Numeric(38, 0);
        var t76 = DecimalType.Numeric(76, 0);
        var t50 = DecimalType.Numeric(50, 0);

        Int128 bad128 = PowersOf10.Int128[38];
        Assert.Equal(3, DecimalRange.IndexOfOutOfRange(new[] { Int128.Zero, Int128.One, -Int128.One, bad128, -bad128 }, t38));

        Int256 bad76 = PowersOf10.Int256Values[76];
        Assert.Equal(2, DecimalRange.IndexOfOutOfRange(new[] { Int256.Zero, Int256.One, -bad76, bad76 }, t76));

        Int256 bad50 = PowersOf10.Int256Values[50];
        Assert.Equal(1, DecimalRange.IndexOfOutOfRange(new[] { Int256.One, bad50, -bad50 }, t50));
    }

    // Values at and around the bound, around the screen thresholds H·2^k for
    // each limb boundary k, and the width's extremes — the places where an
    // off-by-one in the screen would let an out-of-range value through.
    private static IEnumerable<Int128> Candidates128(Int128 bound)
    {
        Int128 max = bound - Int128.One;
        var centres = new List<Int128> { Int128.Zero, max, bound, (max >> 64) << 64, ((max >> 64) + Int128.One) << 64 };
        foreach (Int128 c in centres)
            for (int d = -2; d <= 2; d++)
            {
                Int128 v = c + d;
                yield return v;
                yield return -v;
            }
        yield return Int128.MaxValue;
        yield return Int128.MinValue;
        yield return Int128.MinValue + Int128.One;
    }

    private static IEnumerable<Int256> Candidates256(Int256 bound)
    {
        Int256 max = bound - Int256.One;
        var centres = new List<Int256> { Int256.Zero, max, bound };
        foreach (int k in new[] { 64, 128, 192 })
        {
            centres.Add((max >> k) << k);
            centres.Add(((max >> k) + Int256.One) << k);
        }
        foreach (Int256 c in centres)
            for (int d = -2; d <= 2; d++)
            {
                Int256 v = c + (Int256)d;
                yield return v;
                yield return -v;
            }
        yield return Int256.MaxValue;
        yield return Int256.MinValue;
        yield return Int256.MinValue + Int256.One;
    }
}
