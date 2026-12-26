// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics;

/// <summary>Operations on one hardware vector of doubles, so that a kernel serves 512, 256 and 128 bits.</summary>
internal interface IDoubleLanes<TVector> where TVector : struct
{
    static abstract int Count { get; }

    static abstract TVector Zero { get; }

    static abstract TVector AllBitsSet { get; }

    static abstract TVector Create(double value);

    static abstract TVector Load(ReadOnlySpan<double> values);

    /// <summary>Loads values[offset], values[offset + stride] and so on, one per lane.</summary>
    static abstract TVector Gather(ReadOnlySpan<double> values, int offset, int stride);

    static abstract void Store(TVector vector, Span<double> destination);

    static abstract TVector Add(TVector x, TVector y);

    static abstract TVector Subtract(TVector x, TVector y);

    static abstract TVector Multiply(TVector x, TVector y);

    static abstract TVector Negate(TVector x);

    static abstract TVector FusedMultiplyAdd(TVector x, TVector y, TVector addend);

    static abstract TVector And(TVector x, TVector y);

    static abstract TVector Or(TVector x, TVector y);

    static abstract TVector IsZero(TVector x);

    static abstract TVector IsNormal(TVector x);

    static abstract uint ExtractMostSignificantBits(TVector x);

    static abstract TVector Divide(TVector x, TVector y);

    /// <summary>Adds the lanes in pairs.</summary>
    static abstract double Sum(TVector x);
}

internal readonly struct Lanes512 : IDoubleLanes<Vector512<double>>
{
    public static int Count => Vector512<double>.Count;

    public static Vector512<double> Zero => Vector512<double>.Zero;

    public static Vector512<double> AllBitsSet => Vector512<double>.AllBitsSet;

    public static Vector512<double> Create(double value) => Vector512.Create(value);

    public static Vector512<double> Load(ReadOnlySpan<double> values) => Vector512.Create(values);

    public static Vector512<double> Gather(ReadOnlySpan<double> values, int offset, int stride)
        => Vector512.Create(Lanes256.Gather(values, offset, stride),
            Lanes256.Gather(values, offset + 4 * stride, stride));

    public static void Store(Vector512<double> vector, Span<double> destination) => vector.CopyTo(destination);

    public static Vector512<double> Add(Vector512<double> x, Vector512<double> y) => x + y;

    public static Vector512<double> Subtract(Vector512<double> x, Vector512<double> y) => x - y;

    public static Vector512<double> Multiply(Vector512<double> x, Vector512<double> y) => x * y;

    public static Vector512<double> Negate(Vector512<double> x) => -x;

    public static Vector512<double> FusedMultiplyAdd(Vector512<double> x, Vector512<double> y,
        Vector512<double> addend) => Vector512.FusedMultiplyAdd(x, y, addend);

    public static Vector512<double> And(Vector512<double> x, Vector512<double> y) => x & y;

    public static Vector512<double> Or(Vector512<double> x, Vector512<double> y) => x | y;

    public static Vector512<double> IsZero(Vector512<double> x) => Vector512.Equals(x, Vector512<double>.Zero);

    public static Vector512<double> IsNormal(Vector512<double> x) => Vector512.IsNormal(x);

    public static uint ExtractMostSignificantBits(Vector512<double> x) => (uint)x.ExtractMostSignificantBits();

    public static Vector512<double> Divide(Vector512<double> x, Vector512<double> y) => x / y;

    public static double Sum(Vector512<double> x) => Vector512.Sum(x);
}

internal readonly struct Lanes256 : IDoubleLanes<Vector256<double>>
{
    public static int Count => Vector256<double>.Count;

    public static Vector256<double> Zero => Vector256<double>.Zero;

    public static Vector256<double> AllBitsSet => Vector256<double>.AllBitsSet;

    public static Vector256<double> Create(double value) => Vector256.Create(value);

    public static Vector256<double> Load(ReadOnlySpan<double> values) => Vector256.Create(values);

    public static Vector256<double> Gather(ReadOnlySpan<double> values, int offset, int stride)
        => Vector256.Create(values[offset], values[offset + stride], values[offset + 2 * stride],
            values[offset + 3 * stride]);

    public static void Store(Vector256<double> vector, Span<double> destination) => vector.CopyTo(destination);

    public static Vector256<double> Add(Vector256<double> x, Vector256<double> y) => x + y;

    public static Vector256<double> Subtract(Vector256<double> x, Vector256<double> y) => x - y;

    public static Vector256<double> Multiply(Vector256<double> x, Vector256<double> y) => x * y;

    public static Vector256<double> Negate(Vector256<double> x) => -x;

    public static Vector256<double> FusedMultiplyAdd(Vector256<double> x, Vector256<double> y,
        Vector256<double> addend) => Vector256.FusedMultiplyAdd(x, y, addend);

    public static Vector256<double> And(Vector256<double> x, Vector256<double> y) => x & y;

    public static Vector256<double> Or(Vector256<double> x, Vector256<double> y) => x | y;

    public static Vector256<double> IsZero(Vector256<double> x) => Vector256.Equals(x, Vector256<double>.Zero);

    public static Vector256<double> IsNormal(Vector256<double> x) => Vector256.IsNormal(x);

    public static uint ExtractMostSignificantBits(Vector256<double> x) => x.ExtractMostSignificantBits();

    public static Vector256<double> Divide(Vector256<double> x, Vector256<double> y) => x / y;

    public static double Sum(Vector256<double> x) => Vector256.Sum(x);
}

internal readonly struct Lanes128 : IDoubleLanes<Vector128<double>>
{
    public static int Count => Vector128<double>.Count;

    public static Vector128<double> Zero => Vector128<double>.Zero;

    public static Vector128<double> AllBitsSet => Vector128<double>.AllBitsSet;

    public static Vector128<double> Create(double value) => Vector128.Create(value);

    public static Vector128<double> Load(ReadOnlySpan<double> values) => Vector128.Create(values);

    public static Vector128<double> Gather(ReadOnlySpan<double> values, int offset, int stride)
        => Vector128.Create(values[offset], values[offset + stride]);

    public static void Store(Vector128<double> vector, Span<double> destination) => vector.CopyTo(destination);

    public static Vector128<double> Add(Vector128<double> x, Vector128<double> y) => x + y;

    public static Vector128<double> Subtract(Vector128<double> x, Vector128<double> y) => x - y;

    public static Vector128<double> Multiply(Vector128<double> x, Vector128<double> y) => x * y;

    public static Vector128<double> Negate(Vector128<double> x) => -x;

    public static Vector128<double> FusedMultiplyAdd(Vector128<double> x, Vector128<double> y,
        Vector128<double> addend) => Vector128.FusedMultiplyAdd(x, y, addend);

    public static Vector128<double> And(Vector128<double> x, Vector128<double> y) => x & y;

    public static Vector128<double> Or(Vector128<double> x, Vector128<double> y) => x | y;

    public static Vector128<double> IsZero(Vector128<double> x) => Vector128.Equals(x, Vector128<double>.Zero);

    public static Vector128<double> IsNormal(Vector128<double> x) => Vector128.IsNormal(x);

    public static uint ExtractMostSignificantBits(Vector128<double> x) => x.ExtractMostSignificantBits();

    public static Vector128<double> Divide(Vector128<double> x, Vector128<double> y) => x / y;

    public static double Sum(Vector128<double> x) => Vector128.Sum(x);
}
