// Copyright (c) clast-project. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using Clast.DatabaseDecimal.Arithmetic;
using Clast.DatabaseDecimal.Values;

namespace Clast.DatabaseDecimal.Benchmarks;

/// <summary>
/// The result-precision check on the 128- and 256-bit tiers (#11), separated
/// from the arithmetic it follows.
/// </summary>
/// <remarks>
/// Throw against Ignore on the same add is the cost of the check inside a
/// kernel. The direct-call rows run the checks on finished output outside any
/// kernel: Validate128p38 and Validate256p76 are the SIMD top-limb screen,
/// Validate128p19 and Validate256p50 the SIMD top-pair (sign extension)
/// screen, IndexOf128p38 the exact scalar loop, and the Mask rows the same
/// comparisons writing a mask. The precisions are chosen to land on each branch the
/// wide checks could take: p38 and p76 have a non-zero top 64-bit limb in
/// their bound, p50 has it only in the upper 128-bit half, and p19 in neither.
/// <code>
/// dotnet run -c Release -f net10.0 --project benchmarks/Clast.DatabaseDecimal.Benchmarks -- --filter '*RangeCheck*' --job medium
/// </code>
/// Measure on both ARM64 and x64: Vector&lt;long&gt; has two lanes on NEON
/// and four on AVX2, and the SIMD screen behind Validate128p38 is neutral on
/// an M4 Pro but roughly 3x faster than the exact loop on an i9-12900K.
/// The 256-bit spans (2 MB) do not fit in the 12900K's L2, so the Validate256
/// rows there are bound by reading the span rather than by the comparisons.
/// </remarks>
public class RangeCheckBenchmarks
{
    [Params(65536)] public int N;

    /// <summary>
    /// Byte offset of every buffer from a 64-byte boundary. The buffers are
    /// pinned and aligned so each process measures the same layout: with plain
    /// arrays, 256-bit rows on an i9-12900K split into modes up to ~2x apart.
    /// Offsets 0 and 16 (every other Int256 straddling a cache line) measured
    /// the same there, so only 0 is run; raise it here to re-check.
    /// </summary>
    private const int Offset = 0;

    private byte[] _lb = null!, _rb = null!, _ob = null!, _lb2 = null!, _rb2 = null!, _ob2 = null!;
    private int _lo, _ro, _oo, _lo2, _ro2, _oo2;
    private ulong[] _mask = null!;

    private Span<Int128> L => Slice<Int128>(_lb, _lo);
    private Span<Int128> R => Slice<Int128>(_rb, _ro);
    private Span<Int128> O => Slice<Int128>(_ob, _oo);
    private Span<Int256> L2 => Slice<Int256>(_lb2, _lo2);
    private Span<Int256> R2 => Slice<Int256>(_rb2, _ro2);
    private Span<Int256> O2 => Slice<Int256>(_ob2, _oo2);

    private static readonly DecimalType T19 = DecimalType.Numeric(19, 2);
    private static readonly DecimalType T38 = DecimalType.Numeric(38, 2);
    private static readonly DecimalType T50 = DecimalType.Numeric(50, 2);
    private static readonly DecimalType T76 = DecimalType.Numeric(76, 2);

    [GlobalSetup]
    public void Setup()
    {
        _lb = Alloc<Int128>(out _lo); _rb = Alloc<Int128>(out _ro); _ob = Alloc<Int128>(out _oo);
        _lb2 = Alloc<Int256>(out _lo2); _rb2 = Alloc<Int256>(out _ro2); _ob2 = Alloc<Int256>(out _oo2);
        _mask = new ulong[(N + 63) / 64];

        var rng = new Random(42);
        Span<Int128> l = L, r = R;
        Span<Int256> l2 = L2, r2 = R2;
        for (int i = 0; i < N; i++)
        {
            // halved so the p19 sums stay inside 10^19 and the check passes
            l[i] = rng.NextInt64() / 2; r[i] = rng.NextInt64() / 2;
            l2[i] = rng.NextInt64(); r2[i] = rng.NextInt64();
        }

        // The direct-call rows read the output without running a kernel first.
        SpanAddKernel.Add(L, T38, R, T38, O, T38, DecimalRounding.HalfEven, DecimalOverflow.Ignore);
        SpanAddKernel.Add(L2, T76, R2, T76, O2, T76, DecimalRounding.HalfEven, DecimalOverflow.Ignore);
    }

    // Pinned, with 64 bytes of slack, so the slice can start at Offset bytes past a 64-byte boundary.
    private byte[] Alloc<T>(out int start) where T : unmanaged
    {
        var bytes = GC.AllocateArray<byte>(N * Unsafe.SizeOf<T>() + 128, pinned: true);
        long address = (long)Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0);
        start = (int)((64 - address % 64) % 64) + Offset;
        return bytes;
    }

    private Span<T> Slice<T>(byte[] bytes, int start) where T : unmanaged =>
        MemoryMarshal.Cast<byte, T>(bytes.AsSpan(start, N * Unsafe.SizeOf<T>()));

    // --- inside the kernels ---
    [Benchmark] public void A128p38_Throw() => SpanAddKernel.Add(L, T38, R, T38, O, T38);
    [Benchmark] public void A128p38_Ignore() => SpanAddKernel.Add(L, T38, R, T38, O, T38, DecimalRounding.HalfEven, DecimalOverflow.Ignore);
    [Benchmark] public void A128p19_Throw() => SpanAddKernel.Add(L, T19, R, T19, O, T19);
    [Benchmark] public void A256p76_Throw() => SpanAddKernel.Add(L2, T76, R2, T76, O2, T76);
    [Benchmark] public void A256p76_Ignore() => SpanAddKernel.Add(L2, T76, R2, T76, O2, T76, DecimalRounding.HalfEven, DecimalOverflow.Ignore);
    [Benchmark] public void A256p50_Throw() => SpanAddKernel.Add(L2, T50, R2, T50, O2, T50);

    // --- the checks called directly on finished output, outside any kernel ---
    [Benchmark] public void Validate128p38() => DecimalRange.Validate(O, T38);
    [Benchmark] public void Validate128p19() => DecimalRange.Validate(O, T19);
    [Benchmark] public void Validate256p76() => DecimalRange.Validate(O2, T76);
    [Benchmark] public void Validate256p50() => DecimalRange.Validate(O2, T50);
    [Benchmark] public int IndexOf128p38() => DecimalRange.IndexOfOutOfRange(O, T38);
    [Benchmark] public int Mask128p38() => DecimalRange.WriteOutOfRangeMask(O, T38, _mask);
    [Benchmark] public int Mask256p76() => DecimalRange.WriteOutOfRangeMask(O2, T76, _mask);
    [Benchmark] public int Mask256p50() => DecimalRange.WriteOutOfRangeMask(O2, T50, _mask);
}
