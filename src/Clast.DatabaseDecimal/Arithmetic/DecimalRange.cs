// Copyright (c) clast-project. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET8_0_OR_GREATER
using System.Runtime.Intrinsics;
#endif
using Clast.DatabaseDecimal.Values;

namespace Clast.DatabaseDecimal.Arithmetic;

/// <summary>
/// Checks mantissas against the precision of a <see cref="DecimalType"/>.
/// </summary>
/// <remarks>
/// A mantissa fits a <c>NUMERIC(p,s)</c> when its magnitude is below 10^p. That
/// bound is stricter than the mantissa width: <c>NUMERIC(38,0)</c> allows up to
/// 10^38 - 1, while a 128-bit mantissa reaches about 1.7 × 10^38, and the gap
/// between them is not caught by checked arithmetic.
/// <para>
/// The span methods are the batch counterpart of the scalar ones.
/// <see cref="WriteOutOfRangeMask(ReadOnlySpan{Int128}, DecimalType, Span{ulong})"/>
/// reports every offending element in one pass, which is what a caller wants
/// when overflow means "null this row" rather than "fail the query".
/// </para>
/// </remarks>
public static class DecimalRange
{
    // ================================================================
    // Bounds. A precision at or beyond the width's digit capacity cannot be
    // exceeded by any value of that width, so no bound applies and every value
    // is in range — NUMERIC(19,0) in a 64-bit mantissa, for instance, since
    // long.MaxValue is about 9.2 × 10^18 and the bound would be 10^19.
    // ================================================================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetBound(DecimalType type, out int bound)
    {
        if (type.Precision >= PowersOf10.Int32.Length) { bound = 0; return false; }
        bound = PowersOf10.Int32[type.Precision];
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetBound(DecimalType type, out long bound)
    {
        if (type.Precision >= PowersOf10.Int64.Length) { bound = 0L; return false; }
        bound = PowersOf10.Int64[type.Precision];
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetBound(DecimalType type, out Int128 bound)
    {
        if (type.Precision >= PowersOf10.Int128.Length) { bound = Int128.Zero; return false; }
        bound = PowersOf10.Int128[type.Precision];
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetBound(DecimalType type, out Int256 bound)
    {
        if (type.Precision >= PowersOf10.Int256Values.Length) { bound = Int256.Zero; return false; }
        bound = PowersOf10.Int256Values[type.Precision];
        return true;
    }

    // ================================================================
    // Inclusive bounds, for loops that fold the range test into the
    // arithmetic rather than making a second pass over the output.
    //
    // A type whose precision the width cannot exceed yields the width's own
    // limits, so the comparison is present but never trips. Using a sentinel
    // magnitude instead would misreport MinValue, whose negation is itself.
    // ================================================================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GetBounds(DecimalType type, out int lower, out int upper)
    {
        if (TryGetBound(type, out int bound)) { upper = bound - 1; lower = -upper; }
        else { upper = int.MaxValue; lower = int.MinValue; }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GetBounds(DecimalType type, out long lower, out long upper)
    {
        if (TryGetBound(type, out long bound)) { upper = bound - 1L; lower = -upper; }
        else { upper = long.MaxValue; lower = long.MinValue; }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GetBounds(DecimalType type, out Int128 lower, out Int128 upper)
    {
        if (TryGetBound(type, out Int128 bound)) { upper = bound - Int128.One; lower = -upper; }
        else { upper = Int128.MaxValue; lower = Int128.MinValue; }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GetBounds(DecimalType type, out Int256 lower, out Int256 upper)
    {
        if (TryGetBound(type, out Int256 bound)) { upper = bound - Int256.One; lower = -upper; }
        else { upper = Int256.MaxValue; lower = Int256.MinValue; }
    }

    /// <summary>Reports a result that does not fit the type's precision.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowOutOfRange(DecimalType type) => ThrowOverflow(type);

    // ================================================================
    // Scalar
    // ================================================================

    /// <summary>Whether a 32-bit mantissa fits the type's precision.</summary>
    public static bool IsInRange(int value, DecimalType type) =>
        !TryGetBound(type, out int bound) || (value > -bound && value < bound);

    /// <summary>Whether a 64-bit mantissa fits the type's precision.</summary>
    public static bool IsInRange(long value, DecimalType type) =>
        !TryGetBound(type, out long bound) || (value > -bound && value < bound);

    /// <summary>Whether a 128-bit mantissa fits the type's precision.</summary>
    public static bool IsInRange(Int128 value, DecimalType type) =>
        !TryGetBound(type, out Int128 bound) || (value > -bound && value < bound);

    /// <summary>Whether a 256-bit mantissa fits the type's precision.</summary>
    public static bool IsInRange(Int256 value, DecimalType type) =>
        !TryGetBound(type, out Int256 bound) || (value > -bound && value < bound);

    /// <summary>Throws if a 32-bit mantissa does not fit the type's precision.</summary>
    /// <exception cref="OverflowException">The value needs more than <c>type.Precision</c> digits.</exception>
    public static void Validate(int value, DecimalType type)
    {
        if (!IsInRange(value, type)) ThrowOverflow(type);
    }

    /// <summary>Throws if a 64-bit mantissa does not fit the type's precision.</summary>
    /// <exception cref="OverflowException">The value needs more than <c>type.Precision</c> digits.</exception>
    public static void Validate(long value, DecimalType type)
    {
        if (!IsInRange(value, type)) ThrowOverflow(type);
    }

    /// <summary>Throws if a 128-bit mantissa does not fit the type's precision.</summary>
    /// <exception cref="OverflowException">The value needs more than <c>type.Precision</c> digits.</exception>
    public static void Validate(Int128 value, DecimalType type)
    {
        if (!IsInRange(value, type)) ThrowOverflow(type);
    }

    /// <summary>Throws if a 256-bit mantissa does not fit the type's precision.</summary>
    /// <exception cref="OverflowException">The value needs more than <c>type.Precision</c> digits.</exception>
    public static void Validate(Int256 value, DecimalType type)
    {
        if (!IsInRange(value, type)) ThrowOverflow(type);
    }

    // ================================================================
    // Kernel entry points — apply the caller's DecimalOverflow policy.
    // ================================================================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Enforce(int value, DecimalType type, DecimalOverflow overflow)
    {
        if (overflow == DecimalOverflow.Throw && !IsInRange(value, type)) ThrowOverflow(type);
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long Enforce(long value, DecimalType type, DecimalOverflow overflow)
    {
        if (overflow == DecimalOverflow.Throw && !IsInRange(value, type)) ThrowOverflow(type);
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Int128 Enforce(Int128 value, DecimalType type, DecimalOverflow overflow)
    {
        if (overflow == DecimalOverflow.Throw && !IsInRange(value, type)) ThrowOverflow(type);
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Int256 Enforce(Int256 value, DecimalType type, DecimalOverflow overflow)
    {
        if (overflow == DecimalOverflow.Throw && !IsInRange(value, type)) ThrowOverflow(type);
        return value;
    }

    // ================================================================
    // Batch — validate
    // ================================================================

    /// <summary>Throws if any element does not fit the type's precision.</summary>
    /// <exception cref="OverflowException">Some element needs more than <c>type.Precision</c> digits.</exception>
    public static void Validate(ReadOnlySpan<int> values, DecimalType type)
    {
        if (AnyOutOfRange(values, type)) ThrowOverflow(type);
    }

    /// <summary>Throws if any element does not fit the type's precision.</summary>
    /// <exception cref="OverflowException">Some element needs more than <c>type.Precision</c> digits.</exception>
    public static void Validate(ReadOnlySpan<long> values, DecimalType type)
    {
        if (AnyOutOfRange(values, type)) ThrowOverflow(type);
    }

    // ================================================================
    // "Is anything out of range" — the form the span kernels need, which does
    // not have to locate the offender and so vectorizes cleanly. It runs over
    // output the arithmetic loop just produced, competing with a SIMD add, so a
    // scalar compare here would dominate the operation it is checking.
    //
    // The bound is tested as v > max || v < -max with max = 10^p - 1 rather than
    // via Vector.Abs, whose result for int.MinValue is not the magnitude.
    // ================================================================

    private static bool AnyOutOfRange(ReadOnlySpan<int> values, DecimalType type)
    {
        if (!TryGetBound(type, out int bound)) return false;
        int max = bound - 1;
        int i = 0;

#if NET5_0_OR_GREATER
        if (Vector.IsHardwareAccelerated && values.Length >= Vector<int>.Count)
        {
            ReadOnlySpan<Vector<int>> vv = MemoryMarshal.Cast<int, Vector<int>>(values);
            Vector<int> hi = new Vector<int>(max);
            Vector<int> lo = new Vector<int>(-max);
            Vector<int> acc = Vector<int>.Zero;
            for (int k = 0; k < vv.Length; k++)
            {
                Vector<int> v = vv[k];
                acc |= Vector.GreaterThan(v, hi) | Vector.LessThan(v, lo);
            }
            if (acc != Vector<int>.Zero) return true;
            i = vv.Length * Vector<int>.Count;
        }
#endif

        for (; i < values.Length; i++)
        {
            int v = values[i];
            if (v > max || v < -max) return true;
        }
        return false;
    }

    private static bool AnyOutOfRange(ReadOnlySpan<long> values, DecimalType type)
    {
        if (!TryGetBound(type, out long bound)) return false;
        long max = bound - 1;
        int i = 0;

#if NET5_0_OR_GREATER
        if (Vector.IsHardwareAccelerated && values.Length >= Vector<long>.Count)
        {
            ReadOnlySpan<Vector<long>> vv = MemoryMarshal.Cast<long, Vector<long>>(values);
            Vector<long> hi = new Vector<long>(max);
            Vector<long> lo = new Vector<long>(-max);
            Vector<long> acc = Vector<long>.Zero;
            for (int k = 0; k < vv.Length; k++)
            {
                Vector<long> v = vv[k];
                acc |= Vector.GreaterThan(v, hi) | Vector.LessThan(v, lo);
            }
            if (acc != Vector<long>.Zero) return true;
            i = vv.Length * Vector<long>.Count;
        }
#endif

        for (; i < values.Length; i++)
        {
            long v = values[i];
            if (v > max || v < -max) return true;
        }
        return false;
    }

    /// <summary>Throws if any element does not fit the type's precision.</summary>
    /// <exception cref="OverflowException">Some element needs more than <c>type.Precision</c> digits.</exception>
    public static void Validate(ReadOnlySpan<Int128> values, DecimalType type)
    {
        if (AnyOutOfRange(values, type)) ThrowOverflow(type);
    }

    /// <summary>Throws if any element does not fit the type's precision.</summary>
    /// <exception cref="OverflowException">Some element needs more than <c>type.Precision</c> digits.</exception>
    public static void Validate(ReadOnlySpan<Int256> values, DecimalType type)
    {
        if (AnyOutOfRange(values, type)) ThrowOverflow(type);
    }

    // ================================================================
    // "Is anything out of range" for Int128 — screen the top limbs with SIMD,
    // and fall back to the exact comparison only if the screen trips.
    //
    // Write max = 10^p - 1 as h·2^64 + l, and an element as v = t·2^64 + u
    // with t its signed top limb and 0 <= u < 2^64. Then
    //     t <= h - 1  implies  v <= h·2^64 - 1 <= max, and
    //     t >= -h     implies  v >= -h·2^64     >= -max,
    // so every element with -h <= t <= h - 1 is in range, and the screen need
    // only look at one 64-bit lane in two.
    //
    // With h = 0 (p <= 19) that range is empty. At p19, though, max >= 2^63,
    // so every element whose top limb is the sign extension of its low limb
    // (v is a long) is in range; TopPairsMayExceed tests that, the same screen
    // Int256 uses below p58. Below p19 (only reachable by passing an Int64-tier
    // type) the exact loop runs, as it does when a screen trips.
    //
    // On an i9-12900K (.NET 10, 65536 elements, RangeCheckBenchmarks) the
    // screen takes the check from about 41 us to 13 us, and a 128-bit add with
    // DecimalOverflow.Throw from 98 us to 72 us; at p19 they go from 48 us to
    // 19 us and from about 104 us to 77 us. The p38 screen was neutral on an
    // Apple M4, where Vector<long> has two lanes rather than four (issue #11).
    //
    // NoInlining because Validate inlines into the span kernels, and this loop
    // inlined there would compete for their inlining budget; see
    // SpanDivideKernel.
    // ================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool AnyOutOfRange(ReadOnlySpan<Int128> values, DecimalType type)
    {
        if (!TryGetBound(type, out Int128 bound)) return false;

#if NET5_0_OR_GREATER
        // Vector<long>.Count is even wherever SIMD is accelerated, so the top
        // limbs fall in the same (odd) lanes of every vector.
        if (Vector.IsHardwareAccelerated && BitConverter.IsLittleEndian
            && Vector<long>.Count % 2 == 0 && values.Length >= Vector<long>.Count / 2)
        {
            Int128 max = bound - Int128.One;
            long h = (long)(ulong)(max >> 64);
            ReadOnlySpan<long> words = MemoryMarshal.Cast<Int128, long>(values);
            if (h > 0)
            {
                if (!TopLimbsMayExceed(words, 2, h)) return false;
            }
#if NET8_0_OR_GREATER
            else if (max > long.MaxValue && Vector<long>.Count <= 4)
            {
                // p19: h = 0 but max >= 2^63, so every element that is a
                // sign-extended long is in range; the low limb needs no bound.
                if (!TopPairsMayExceed(words, 2, 0L, long.MaxValue)) return false;
            }
#endif
        }
#endif

        return IndexOfOutOfRange(values, type) >= 0;
    }

    // ================================================================
    // "Is anything out of range" for Int256 — the same idea, with two screens.
    // As longs an element is w0..w3, w3 the signed top limb, and
    // max = 10^p - 1 has limbs h0..h3.
    //
    // p >= 58: h3 > 0, and exactly as for Int128, every element with
    // -h3 <= w3 <= h3 - 1 is in range.
    //
    // p <= 57: h3 = 0 and 2 <= h2 < 2^63 (p >= 39). If w3 is the sign extension
    // of w2, the upper half is the signed 64-bit s = w2 and v = s·2^128 + r with
    // 0 <= r < 2^128, so -h2 <= s <= h2 - 1 bounds v to
    // [-h2·2^128, h2·2^128 - 1], inside [-max, max]. The w3 test needs w2 in
    // the same lane, which one shuffle swapping adjacent lanes provides. (A
    // second load one word along did the same but split a cache line on every
    // other element and was slower than the exact loop on an i9-12900K.)
    //
    // On an i9-12900K (.NET 10, 65536 elements) the check goes from about
    // 40 us to 34 us at p76 and from 51 us to 37 us at p50, and a 256-bit add
    // with DecimalOverflow.Throw from about 166 us to 160 us and 175 us to
    // 162 us. At this size the 2 MB span is past L2, and even the screens are
    // bound by reading it.
    //
    // Below p39 (only reachable by passing an Int128-tier type) both are 0 and
    // the exact loop runs, as it does when either screen trips.
    // ================================================================

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool AnyOutOfRange(ReadOnlySpan<Int256> values, DecimalType type)
    {
        if (!TryGetBound(type, out Int256 bound)) return false;

#if NET5_0_OR_GREATER
        int lanes = Vector<long>.Count;
        if (Vector.IsHardwareAccelerated && BitConverter.IsLittleEndian && (lanes == 2 || lanes % 4 == 0))
        {
            UInt128 upper = (bound - Int256.One).Upper;
            long h3 = (long)(ulong)(upper >> 64);
            long h2 = (long)(ulong)upper;
            ReadOnlySpan<long> words = MemoryMarshal.Cast<Int256, long>(values);
            if (h3 > 0)
            {
                if (words.Length >= lanes && !TopLimbsMayExceed(words, 4, h3)) return false;
            }
#if NET8_0_OR_GREATER
            else if (h2 > 0 && lanes <= 4)
            {
                if (words.Length >= lanes && !TopPairsMayExceed(words, 4, RangeBias(h2), RangeLimit(h2))) return false;
            }
#endif
        }
#endif

        return IndexOfOutOfRange(values, type) >= 0;
    }

#if NET5_0_OR_GREATER
    // The screens test each lane with a single signed compare, since on x64
    // vpcmpgtq (like the shuffle below) issues on one port only and two
    // compares per vector made the loops port-bound rather than memory-bound.
    // For a range, -h <= x <= h - 1 is (ulong)(x + h) <= 2h - 1, and adding
    // long.MinValue to both sides turns that unsigned compare into a signed
    // one: the lane trips when x + bias > limit, with bias = h + MinValue and
    // limit = 2h - 1 + MinValue (wrapping). A lane with bias 0 and limit
    // MaxValue never trips.

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long RangeBias(long h) => unchecked(h + long.MinValue);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long RangeLimit(long h) => unchecked(2 * h - 1 + long.MinValue);

    /// <summary>
    /// Whether the top limb of any element of <paramref name="limbs"/> words
    /// lies outside [-h, h - 1]. False means every element is in range; true
    /// means only that the exact comparison has to decide.
    /// </summary>
    /// <remarks>
    /// The lane count and <paramref name="limbs"/> are powers of two. When a
    /// vector holds whole elements, every vector has its top limbs in the same
    /// lanes. When it holds half an element (Int256 with two lanes), only the
    /// second vector of each element has a top limb, and the others are skipped.
    /// </remarks>
    private static bool TopLimbsMayExceed(ReadOnlySpan<long> words, int limbs, long h)
    {
        int lanes = Vector<long>.Count;
        int stride = Math.Max(1, limbs / lanes);
        Span<long> biases = stackalloc long[lanes];
        Span<long> limits = stackalloc long[lanes];
        for (int j = 0; j < lanes; j++)
        {
            bool top = ((stride - 1) * lanes + j) % limbs == limbs - 1;
            biases[j] = top ? RangeBias(h) : 0L;
            limits[j] = top ? RangeLimit(h) : long.MaxValue;   // other limbs never trip
        }
        var bias = new Vector<long>(biases);
        var limit = new Vector<long>(limits);

        ReadOnlySpan<Vector<long>> vv = MemoryMarshal.Cast<long, Vector<long>>(words);
        Vector<long> acc = Vector<long>.Zero;
        for (int k = stride - 1; k < vv.Length; k += stride)
            acc |= Vector.GreaterThan(vv[k] + bias, limit);
        // A partial last vector is covered by one more vector ending at the last
        // word, overlapping words already screened. It only arises when a vector
        // holds whole elements; both counts are then multiples of the element
        // size, so it starts on an element boundary and the same lanes apply,
        // with no scalar tail to keep in step.
        if (words.Length % lanes != 0)
            acc |= Vector.GreaterThan(new Vector<long>(words.Slice(words.Length - lanes)) + bias, limit);
        return acc != Vector<long>.Zero;
    }

#if NET8_0_OR_GREATER
    /// <summary>
    /// Whether the top two limbs (t, the top, and u below it) of any element
    /// of <paramref name="limbs"/> words may fail to be a sign-extended u in
    /// the range given by <paramref name="lowBias"/> and
    /// <paramref name="lowLimit"/>: true if some u is out of that range, or
    /// some t is not the sign extension of its u. False means every element is
    /// in range; true means only that the exact comparison has to decide. For
    /// two or four lanes.
    /// </summary>
    /// <remarks>
    /// Swapping adjacent lanes (one in-register shuffle) puts each u beside
    /// its t. In the t lane, t + (u >>> 63) is zero exactly when t is the sign
    /// extension of u, and with bias and limit both long.MinValue the common
    /// compare trips on anything else. The loop and the partial last vector
    /// are as in <see cref="TopLimbsMayExceed"/>.
    /// </remarks>
    private static bool TopPairsMayExceed(ReadOnlySpan<long> words, int limbs, long lowBias, long lowLimit)
    {
        int lanes = Vector<long>.Count;
        int stride = Math.Max(1, limbs / lanes);
        Span<long> biases = stackalloc long[lanes];
        Span<long> limits = stackalloc long[lanes];
        Span<long> mask = stackalloc long[lanes];
        for (int j = 0; j < lanes; j++)
        {
            int limb = ((stride - 1) * lanes + j) % limbs;
            bool u = limb == limbs - 2, t = limb == limbs - 1;
            biases[j] = u ? lowBias : t ? long.MinValue : 0L;
            limits[j] = u ? lowLimit : t ? long.MinValue : long.MaxValue;
            mask[j] = t ? -1L : 0L;
        }
        var bias = new Vector<long>(biases);
        var limit = new Vector<long>(limits);
        var top = new Vector<long>(mask);

        ReadOnlySpan<Vector<long>> vv = MemoryMarshal.Cast<long, Vector<long>>(words);
        Vector<long> acc = Vector<long>.Zero;
        for (int k = stride - 1; k < vv.Length; k += stride)
            acc |= TopPairTrips(vv[k], bias, limit, top);
        if (words.Length % lanes != 0)
            acc |= TopPairTrips(new Vector<long>(words.Slice(words.Length - lanes)), bias, limit, top);
        return acc != Vector<long>.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<long> TopPairTrips(Vector<long> v, Vector<long> bias, Vector<long> limit, Vector<long> top) =>
        Vector.GreaterThan(v + (Vector.ShiftRightLogical(SwapAdjacentLanes(v), 63) & top) + bias, limit);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<long> SwapAdjacentLanes(Vector<long> v) =>
        Vector<long>.Count == 4
            ? Vector256.Shuffle(v.AsVector256(), Vector256.Create(1L, 0L, 3L, 2L)).AsVector()
            : Vector128.Shuffle(v.AsVector128(), Vector128.Create(1L, 0L)).AsVector();
#endif
#endif

    // ================================================================
    // Batch — locate the first offender
    // ================================================================

    /// <summary>Index of the first element outside the type's precision, or -1.</summary>
    public static int IndexOfOutOfRange(ReadOnlySpan<int> values, DecimalType type)
    {
        if (!TryGetBound(type, out int bound)) return -1;
        for (int i = 0; i < values.Length; i++)
        {
            int v = values[i];
            if (v <= -bound || v >= bound) return i;
        }
        return -1;
    }

    /// <summary>Index of the first element outside the type's precision, or -1.</summary>
    public static int IndexOfOutOfRange(ReadOnlySpan<long> values, DecimalType type)
    {
        if (!TryGetBound(type, out long bound)) return -1;
        for (int i = 0; i < values.Length; i++)
        {
            long v = values[i];
            if (v <= -bound || v >= bound) return i;
        }
        return -1;
    }

    /// <summary>Index of the first element outside the type's precision, or -1.</summary>
    public static int IndexOfOutOfRange(ReadOnlySpan<Int128> values, DecimalType type)
    {
        if (!TryGetBound(type, out Int128 bound)) return -1;
        Int128 lower = -bound;
        for (int i = 0; i < values.Length; i++)
        {
            Int128 v = values[i];
            if (v <= lower || v >= bound) return i;
        }
        return -1;
    }

    /// <summary>Index of the first element outside the type's precision, or -1.</summary>
    public static int IndexOfOutOfRange(ReadOnlySpan<Int256> values, DecimalType type)
    {
        if (!TryGetBound(type, out Int256 bound)) return -1;
        Int256 lower = -bound;
        for (int i = 0; i < values.Length; i++)
        {
            Int256 v = values[i];
            if (v <= lower || v >= bound) return i;
        }
        return -1;
    }

    // ================================================================
    // Batch — flag every offender
    //
    // Bit i of the mask corresponds to values[i]: word i >> 6, bit i & 63. The
    // words covering the span are fully written, so the caller does not have to
    // clear the buffer first; bits past the end of the span are left zero.
    // ================================================================

    /// <summary>Number of 64-bit words <c>WriteOutOfRangeMask</c> needs for a span of this length.</summary>
    public static int MaskWordCount(int length) => (length + 63) >> 6;

    /// <summary>
    /// Flags every element outside the type's precision in <paramref name="mask"/>
    /// and returns how many there were.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="mask"/> is shorter than <see cref="MaskWordCount"/>.</exception>
    public static int WriteOutOfRangeMask(ReadOnlySpan<int> values, DecimalType type, Span<ulong> mask)
    {
        Span<ulong> words = PrepareMask(values.Length, mask);
        if (!TryGetBound(type, out int bound)) return 0;

        int count = 0;
        for (int i = 0; i < values.Length; i++)
        {
            int v = values[i];
            if (v > -bound && v < bound) continue;
            words[i >> 6] |= 1UL << (i & 63);
            count++;
        }
        return count;
    }

    /// <summary>
    /// Flags every element outside the type's precision in <paramref name="mask"/>
    /// and returns how many there were.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="mask"/> is shorter than <see cref="MaskWordCount"/>.</exception>
    public static int WriteOutOfRangeMask(ReadOnlySpan<long> values, DecimalType type, Span<ulong> mask)
    {
        Span<ulong> words = PrepareMask(values.Length, mask);
        if (!TryGetBound(type, out long bound)) return 0;

        int count = 0;
        for (int i = 0; i < values.Length; i++)
        {
            long v = values[i];
            if (v > -bound && v < bound) continue;
            words[i >> 6] |= 1UL << (i & 63);
            count++;
        }
        return count;
    }

    /// <summary>
    /// Flags every element outside the type's precision in <paramref name="mask"/>
    /// and returns how many there were.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="mask"/> is shorter than <see cref="MaskWordCount"/>.</exception>
    public static int WriteOutOfRangeMask(ReadOnlySpan<Int128> values, DecimalType type, Span<ulong> mask)
    {
        Span<ulong> words = PrepareMask(values.Length, mask);
        if (!TryGetBound(type, out Int128 bound)) return 0;
        Int128 lower = -bound;

        int count = 0;
        for (int i = 0; i < values.Length; i++)
        {
            Int128 v = values[i];
            if (v > lower && v < bound) continue;
            words[i >> 6] |= 1UL << (i & 63);
            count++;
        }
        return count;
    }

    /// <summary>
    /// Flags every element outside the type's precision in <paramref name="mask"/>
    /// and returns how many there were.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="mask"/> is shorter than <see cref="MaskWordCount"/>.</exception>
    public static int WriteOutOfRangeMask(ReadOnlySpan<Int256> values, DecimalType type, Span<ulong> mask)
    {
        Span<ulong> words = PrepareMask(values.Length, mask);
        if (!TryGetBound(type, out Int256 bound)) return 0;
        Int256 lower = -bound;

        int count = 0;
        for (int i = 0; i < values.Length; i++)
        {
            Int256 v = values[i];
            if (v > lower && v < bound) continue;
            words[i >> 6] |= 1UL << (i & 63);
            count++;
        }
        return count;
    }

    private static Span<ulong> PrepareMask(int length, Span<ulong> mask)
    {
        int words = MaskWordCount(length);
        if (mask.Length < words)
            throw new ArgumentException(
                $"Mask must be at least {words} words for {length} values.", nameof(mask));

        Span<ulong> used = mask.Slice(0, words);
        used.Clear();
        return used;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowOverflow(DecimalType type) =>
        throw new OverflowException($"The result does not fit {type}.");
}
