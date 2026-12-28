// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Statistics;

public static partial class Distances
{
    // Shorter rows are as fast in one loop.
    private const int MinimumLanesLength = 16;

    // Accumulates the differences from left to right, or in lanes for a long row. Neither the element type nor the
    // processor's vectors affect the order, so they do not affect the bits of the result. Inlining this into a
    // larger method can leave the total in memory, which doubles the time of a short row.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Accumulate<T, TReduction>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, INumberBase<T>
        where TReduction : IReduction
    {
        double total = 0;
        if (x.Length >= MinimumLanesLength)
        {
            var blocks = x.Length - x.Length % Vector256<double>.Count;
            total = AccumulateLanes<T, TReduction>(x[..blocks], y[..blocks]);
            x = x[blocks..];
            y = y[blocks..];
        }

        for (var i = 0; i < x.Length; i++)
        {
            total = TReduction.Add(total, Difference(x[i], y[i]));
        }

        return total;
    }

    // Each of four lanes takes every fourth difference. In the caller, the vector code would slow down short rows too.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double AccumulateLanes<T, TReduction>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, INumberBase<T>
        where TReduction : IReduction
    {
        double lane0 = 0, lane1 = 0, lane2 = 0, lane3 = 0;
        if (typeof(T) == typeof(double) && Vector128.IsHardwareAccelerated)
        {
            ReadOnlySpan<Vector256<double>> left, right;
            // SAFETY: T is double, and a vector is four doubles that can hold any bits. The spans have a multiple of
            // four elements, and the views keep their bounds and lifetimes.
            unsafe
            {
                left = MemoryMarshal.Cast<T, Vector256<double>>(x);
                right = MemoryMarshal.Cast<T, Vector256<double>>(y);
            }

            var lanes = Vector256<double>.Zero;
            for (var i = 0; i < left.Length; i++)
            {
                lanes = TReduction.Add(lanes, left[i] - right[i]);
            }

            (lane0, lane1, lane2, lane3) = (lanes[0], lanes[1], lanes[2], lanes[3]);
        }
        else
        {
            for (var i = 0; i < x.Length; i += 4)
            {
                lane0 = TReduction.Add(lane0, Difference(x[i], y[i]));
                lane1 = TReduction.Add(lane1, Difference(x[i + 1], y[i + 1]));
                lane2 = TReduction.Add(lane2, Difference(x[i + 2], y[i + 2]));
                lane3 = TReduction.Add(lane3, Difference(x[i + 3], y[i + 3]));
            }
        }

        return TReduction.Combine(TReduction.Combine(lane0, lane2), TReduction.Combine(lane1, lane3));
    }

    private interface IReduction
    {
        static abstract double Add(double total, double difference);

        static abstract Vector256<double> Add(Vector256<double> total, Vector256<double> difference);

        static abstract double Combine(double x, double y);
    }

    private readonly struct SquareSum : IReduction
    {
        public static double Add(double total, double difference) => total + difference * difference;

        public static Vector256<double> Add(Vector256<double> total, Vector256<double> difference)
            => total + difference * difference;

        public static double Combine(double x, double y) => x + y;
    }

    private readonly struct AbsoluteSum : IReduction
    {
        public static double Add(double total, double difference) => total + Math.Abs(difference);

        public static Vector256<double> Add(Vector256<double> total, Vector256<double> difference)
            => total + Vector256.Abs(difference);

        public static double Combine(double x, double y) => x + y;
    }

    // Both forms of the maximum return NaN if either argument is NaN.
    private readonly struct AbsoluteMaximum : IReduction
    {
        public static double Add(double total, double difference) => Math.Max(total, Math.Abs(difference));

        public static Vector256<double> Add(Vector256<double> total, Vector256<double> difference)
            => Vector256.Max(total, Vector256.Abs(difference));

        public static double Combine(double x, double y) => Math.Max(x, y);
    }
}
