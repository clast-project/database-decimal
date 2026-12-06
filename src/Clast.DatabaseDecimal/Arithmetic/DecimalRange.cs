// Copyright (c) clast-project. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    // only look at one 64-bit lane in two. With h = 0 (p <= 19) that range is
    // empty, so the exact loop runs as before.
    //
    // On an i9-12900K (.NET 10, 65536 elements, RangeCheckBenchmarks) the
    // screen takes the check from about 41 us to 13 us, and a 128-bit add with
    // DecimalOverflow.Throw from 98 us to 72 us. It was neutral on an Apple
    // M4, where Vector<long> has two lanes rather than four (issue #11).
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
            long h = (long)(ulong)((bound - Int128.One) >> 64);
            if (h > 0 && !TopLimbsMayExceed(MemoryMarshal.Cast<Int128, long>(values), 2, h))
                return false;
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
    // [-h2·2^128, h2·2^128 - 1], inside [-max, max]. Testing "w3 is the sign
    // of w2" needs both words in one lane, so the screen loads the words twice,
    // one word apart: where the first load holds w2, the second holds w3.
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
            else if (h2 > 0)
            {
                if (words.Length > lanes && !UpperHalvesMayExceed(words, h2)) return false;
            }
        }
#endif

        return IndexOfOutOfRange(values, type) >= 0;
    }

#if NET5_0_OR_GREATER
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
        Span<long> upper = stackalloc long[lanes];
        Span<long> lower = stackalloc long[lanes];
        for (int j = 0; j < lanes; j++)
        {
            bool top = ((stride - 1) * lanes + j) % limbs == limbs - 1;
            upper[j] = top ? h - 1 : long.MaxValue;   // other limbs never trip
            lower[j] = top ? -h : long.MinValue;
        }
        var hi = new Vector<long>(upper);
        var lo = new Vector<long>(lower);

        ReadOnlySpan<Vector<long>> vv = MemoryMarshal.Cast<long, Vector<long>>(words);
        Vector<long> acc = Vector<long>.Zero;
        for (int k = stride - 1; k < vv.Length; k += stride)
        {
            Vector<long> v = vv[k];
            acc |= Vector.GreaterThan(v, hi) | Vector.LessThan(v, lo);
        }
        // A partial last vector is covered by one more vector ending at the last
        // word, overlapping words already screened. It only arises when a vector
        // holds whole elements; both counts are then multiples of the element
        // size, so it starts on an element boundary and the same lanes apply,
        // with no scalar tail to keep in step.
        if (words.Length % lanes != 0)
        {
            var last = new Vector<long>(words.Slice(words.Length - lanes));
            acc |= Vector.GreaterThan(last, hi) | Vector.LessThan(last, lo);
        }
        return acc != Vector<long>.Zero;
    }

    /// <summary>
    /// Whether the upper 128-bit half (w3:w2) of any Int256 in
    /// <paramref name="words"/> may lie outside [-h, h - 1]: true if some w2
    /// is outside it, or some w3 is not the sign extension of its w2. False
    /// means every element is in range; true means only that the exact
    /// comparison has to decide. Needs more than one vector of words.
    /// </summary>
    private static bool UpperHalvesMayExceed(ReadOnlySpan<long> words, long h)
    {
        int lanes = Vector<long>.Count;
        int n = words.Length;
        ref long w = ref MemoryMarshal.GetReference(words);

        // a is loaded at word s and b at s + 1. With four or more lanes, s steps
        // over whole vectors from 0, so w2 is in lanes 2, 6, ...; with two
        // lanes, s is word 1 of each element (w1, w2), w2 is in lane 1, and
        // b = (w2, w3).
        int s = lanes == 2 ? 1 : 0;
        int step = lanes == 2 ? 4 : lanes;
        UpperHalfLanes(s, h, out Vector<long> hi, out Vector<long> lo, out Vector<long> sel);
        Vector<long> acc = Vector<long>.Zero;
        for (; s + lanes < n; s += step)   // b, ending at word s + lanes, stays inside
        {
            Vector<long> a = LoadAt(ref w, s), b = LoadAt(ref w, s + 1);
            acc |= Vector.GreaterThan(a, hi) | Vector.LessThan(a, lo)
                 | ((b ^ Vector.LessThan(a, Vector<long>.Zero)) & sel);
        }

        // The loop stops short of the last element when b would run past the
        // end; one more pair with b ending at the last word covers it. Its w2
        // lanes differ from the loop's, so it gets its own bounds.
        s = n - lanes - 1;
        UpperHalfLanes(s, h, out hi, out lo, out sel);
        {
            Vector<long> a = LoadAt(ref w, s), b = LoadAt(ref w, s + 1);
            acc |= Vector.GreaterThan(a, hi) | Vector.LessThan(a, lo)
                 | ((b ^ Vector.LessThan(a, Vector<long>.Zero)) & sel);
        }
        return acc != Vector<long>.Zero;
    }

    /// <summary>
    /// Bounds for a vector loaded at word <paramref name="start"/>: lanes on a
    /// w2 get [-h, h - 1] and a set <paramref name="sel"/>; the rest never trip.
    /// </summary>
    private static void UpperHalfLanes(int start, long h, out Vector<long> hi, out Vector<long> lo, out Vector<long> sel)
    {
        int lanes = Vector<long>.Count;
        Span<long> upper = stackalloc long[lanes];
        Span<long> lower = stackalloc long[lanes];
        Span<long> mask = stackalloc long[lanes];
        for (int j = 0; j < lanes; j++)
        {
            bool w2 = ((start + j) & 3) == 2;
            upper[j] = w2 ? h - 1 : long.MaxValue;
            lower[j] = w2 ? -h : long.MinValue;
            mask[j] = w2 ? -1L : 0L;
        }
        hi = new Vector<long>(upper);
        lo = new Vector<long>(lower);
        sel = new Vector<long>(mask);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<long> LoadAt(ref long words, int index) =>
        Unsafe.ReadUnaligned<Vector<long>>(ref Unsafe.As<long, byte>(ref Unsafe.Add(ref words, index)));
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
