// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.SignalProcessing;

/// <summary>Which part of the full linear convolution or correlation to return.</summary>
public enum ConvolutionMode
{
    /// <summary>All n + m − 1 samples, with zero extension at the boundaries.</summary>
    Full,

    /// <summary>Return n samples, dropping floor((m − 1)/2) from the start of the full result.</summary>
    Same,

    /// <summary>Only samples where the shorter input lies entirely inside the longer one.</summary>
    Valid,
}

/// <summary>How to evaluate a linear convolution or correlation.</summary>
public enum ConvolutionMethod
{
    /// <summary>Choose a method based on the number of products and padded transform length.</summary>
    Auto,

    /// <summary>Compute the overlapping dot products directly.</summary>
    Direct,

    /// <summary>Multiply zero-padded Fourier transforms and apply the inverse transform.</summary>
    Fft,
}

/// <summary>Linear convolution and correlation of non-empty real signals.</summary>
/// <remarks>
/// A non-finite input makes every output NaN. Destination buffers must be disjoint from the inputs.
/// Any extra elements at the end of a destination are left unchanged.
/// </remarks>
public static partial class Signal
{
    /// <summary>Returns the linear convolution of x and y. Full sample k sums x[i] times y[k − i].</summary>
    /// <exception cref="ArgumentOutOfRangeException">An input is empty, the mode or method is not a named one, or the
    /// result or its transform is too long.</exception>
    public static double[] Convolve(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        ConvolutionMode mode = ConvolutionMode.Full, ConvolutionMethod method = ConvolutionMethod.Auto)
    {
        var result = new double[Window(x.Length, y.Length, mode, nameof(x), nameof(y)).Length];
        Convolve(x, y, result, mode, method);
        return result;
    }

    /// <summary>Writes the linear convolution of x and y into a separate destination.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An input is empty, the mode or method is not a named one, or the
    /// result or its transform is too long.</exception>
    /// <exception cref="ArgumentException">The destination is too short or overlaps an input.</exception>
    public static void Convolve(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination,
        ConvolutionMode mode = ConvolutionMode.Full, ConvolutionMethod method = ConvolutionMethod.Auto) =>
        Combine(x, y, destination, mode, method, correlate: false);

    /// <summary>Returns the uncentered cross-correlation of x and y. Lag k sums x[i + k] times y[i].</summary>
    /// <exception cref="ArgumentOutOfRangeException">An input is empty, the mode or method is not a named one, or the
    /// result or its transform is too long.</exception>
    public static double[] Correlate(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        ConvolutionMode mode = ConvolutionMode.Full, ConvolutionMethod method = ConvolutionMethod.Auto)
    {
        var result = new double[Window(x.Length, y.Length, mode, nameof(x), nameof(y)).Length];
        Correlate(x, y, result, mode, method);
        return result;
    }

    /// <summary>Writes the uncentered cross-correlation of x and y into a separate destination.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An input is empty, the mode or method is not a named one, or the
    /// result or its transform is too long.</exception>
    /// <exception cref="ArgumentException">The destination is too short or overlaps an input.</exception>
    public static void Correlate(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination,
        ConvolutionMode mode = ConvolutionMode.Full, ConvolutionMethod method = ConvolutionMethod.Auto) =>
        Combine(x, y, destination, mode, method, correlate: true);

    /// <summary>Returns the lags of the cross-correlation in output order. Full lags run from 1 − m to n − 1.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A length is not positive, the mode is not a named one, or the
    /// result is too long.</exception>
    public static int[] CorrelationLags(int xLength, int yLength, ConvolutionMode mode = ConvolutionMode.Full)
    {
        var (offset, length) = Window(xLength, yLength, mode, nameof(xLength), nameof(yLength));
        var first = offset - (yLength - 1);
        var lags = new int[length];
        for (var i = 0; i < length; i++)
        {
            lags[i] = first + i;
        }

        return lags;
    }

    /// <summary>Returns the autocovariances about the sample mean for lags zero through maxLag inclusive.</summary>
    /// <remarks>By default all n lags are returned. Divide by n, or by n − lag when adjusted.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty, maxLag is outside 0 to n − 1, the method is
    /// not a named one, or the transform is too long.</exception>
    public static double[] Autocovariance(ReadOnlySpan<double> x, int? maxLag = null,
        bool adjusted = false, ConvolutionMethod method = ConvolutionMethod.Auto)
    {
        var result = new double[LagCount(x, maxLag)];
        Autocovariance(x, result, maxLag, adjusted, method);
        return result;
    }

    /// <summary>Writes autocovariances at nonnegative lags into a separate destination.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty, maxLag is outside 0 to n − 1, the method is
    /// not a named one, or the transform is too long.</exception>
    /// <exception cref="ArgumentException">The destination is too short or overlaps an input.</exception>
    public static void Autocovariance(ReadOnlySpan<double> x, Span<double> destination, int? maxLag = null,
        bool adjusted = false, ConvolutionMethod method = ConvolutionMethod.Auto) =>
        AutoProducts(x, destination, maxLag, adjusted, method, normalize: false);

    /// <summary>Returns autocovariances divided by the lag-zero covariance. A constant signal gives NaN.</summary>
    /// <remarks>Return lags zero through maxLag (default n − 1). Adjusting divides by n − lag before normalizing.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty, maxLag is outside 0 to n − 1, the method is
    /// not a named one, or the transform is too long.</exception>
    public static double[] Autocorrelation(ReadOnlySpan<double> x, int? maxLag = null,
        bool adjusted = false, ConvolutionMethod method = ConvolutionMethod.Auto)
    {
        var result = new double[LagCount(x, maxLag)];
        Autocorrelation(x, result, maxLag, adjusted, method);
        return result;
    }

    /// <summary>Writes normalized autocovariances at nonnegative lags into a separate destination.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty, maxLag is outside 0 to n − 1, the method is
    /// not a named one, or the transform is too long.</exception>
    /// <exception cref="ArgumentException">The destination is too short or overlaps an input.</exception>
    public static void Autocorrelation(ReadOnlySpan<double> x, Span<double> destination, int? maxLag = null,
        bool adjusted = false, ConvolutionMethod method = ConvolutionMethod.Auto) =>
        AutoProducts(x, destination, maxLag, adjusted, method, normalize: true);

    private static (int Offset, int Length) Window(int xLength, int yLength, ConvolutionMode mode, string xName,
        string yName)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(xLength, xName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(yLength, yName);
        var (offset, count) = mode switch
        {
            ConvolutionMode.Full => (0, (long)xLength + yLength - 1),
            ConvolutionMode.Same => ((yLength - 1) / 2, xLength),
            ConvolutionMode.Valid => (Math.Min(xLength, yLength) - 1, Math.Abs(xLength - yLength) + 1),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
        if (count > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(xName, "The requested result exceeds the array limit.");
        }

        return (offset, (int)count);
    }

    private static int LagCount(ReadOnlySpan<double> x, int? maxLag)
    {
        ArgumentOutOfRangeException.ThrowIfZero(x.Length, nameof(x));
        var last = maxLag ?? (x.Length - 1);
        if ((uint)last >= (uint)x.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLag));
        }

        return last + 1;
    }

    private static void Combine(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination,
        ConvolutionMode mode, ConvolutionMethod method, bool correlate)
    {
        var (offset, length) = Window(x.Length, y.Length, mode, nameof(x), nameof(y));
        ValidateDestination(x, y, destination, length);
        destination = destination[..length];

        var products = Math.Min((long)x.Length * y.Length, (long)length * Math.Min(x.Length, y.Length));
        // Circular wraparound may change samples of the full result outside the requested part.
        var full = (long)x.Length + y.Length - 1;
        var required = Math.Max(Math.Max(x.Length, y.Length), Math.Max(full - offset, (long)offset + length));
        var padded = TransformLength(method, required, products, autocorrelation: false);
        var xMax = Math.Abs(TensorPrimitives.MaxMagnitude(x));
        var yMax = Math.Abs(TensorPrimitives.MaxMagnitude(y));
        if (!double.IsFinite(xMax) || !double.IsFinite(yMax))
        {
            destination.Fill(double.NaN);
            return;
        }

        if (xMax == 0 || yMax == 0)
        {
            destination.Clear();
            return;
        }

        var xScale = Exponent(xMax);
        var yScale = Exponent(yMax);
        if (padded > 0)
        {
            TransformProducts(x, y, destination, padded, offset, correlate, xScale, yScale);
            return;
        }

        var extreme = xScale != 0 || yScale != 0;
        if (correlate)
        {
            Direct(x, y, destination, offset - (y.Length - 1), extreme);
        }
        else if (x.Length < y.Length)
        {
            DirectConvolution(y, x, destination, offset, extreme);
        }
        else
        {
            DirectConvolution(x, y, destination, offset, extreme);
        }
    }

    private static void ValidateDestination(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination,
        int length)
    {
        if (destination.Length < length || destination.Overlaps(x) || destination.Overlaps(y))
        {
            throw new ArgumentException("Supply disjoint storage for the requested result.", nameof(destination));
        }
    }

    private static void DirectConvolution(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination,
        int offset, bool extreme)
    {
        // Reverse the shorter operand once so every overlap becomes a contiguous dot product.
        double[]? buffer = null;
        Span<double> reversed = y.Length <= 256 ? stackalloc double[y.Length]
            : (buffer = ArrayPool<double>.Shared.Rent(y.Length)).AsSpan(0, y.Length);
        try
        {
            y.CopyTo(reversed);
            reversed.Reverse();
            Direct(x, reversed, destination, offset - (y.Length - 1), extreme);
        }
        finally
        {
            if (buffer is not null)
            {
                ArrayPool<double>.Shared.Return(buffer);
            }
        }
    }

    private static void Direct(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination, int firstLag,
        bool extreme)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            var lag = firstLag + i;
            var left = x[Math.Max(0, lag)..];
            var right = y[Math.Max(0, -lag)..];
            var overlap = Math.Min(left.Length, right.Length);
            destination[i] = extreme
                ? SpectralProduct.Dot(left[..overlap], right[..overlap]).Restore()
                : TensorPrimitives.Dot(left[..overlap], right[..overlap]);
        }
    }

    private static void AutoProducts(ReadOnlySpan<double> x, Span<double> destination, int? maxLag, bool adjusted,
        ConvolutionMethod method, bool normalize)
    {
        var count = LagCount(x, maxLag);
        ValidateDestination(x, default, destination, count);
        destination = destination[..count];

        // Padding by the last requested lag suffices to prevent circular wraparound.
        var products = (long)count * (2L * x.Length - count + 1) / 2;
        var padded = TransformLength(method, (long)x.Length + count - 1, products, autocorrelation: true);
        if (!double.IsFinite(TensorPrimitives.MaxMagnitude(x)))
        {
            destination.Fill(double.NaN);
            return;
        }

        var center = new SampleCenter<double, double>(x);
        if (center.IsConstant)
        {
            destination.Fill(normalize ? double.NaN : 0);
            return;
        }

        var buffer = ArrayPool<double>.Shared.Rent(x.Length);
        try
        {
            var values = buffer.AsSpan(0, x.Length);
            for (var i = 0; i < x.Length; i++)
            {
                values[i] = center.GetDeviation(x[i]);
            }

            if (padded > 0)
            {
                TransformProducts(values, default, destination, padded, 0, true, 0, 0);
            }
            else
            {
                Direct(values, values, destination, 0, extreme: false);
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }

        // Cancel the scale before restoring units, so even subnormal signals have a usable ACF.
        var variance = destination[0] / x.Length;
        for (var lag = 0; lag < count; lag++)
        {
            var covariance = destination[lag] / (adjusted ? x.Length - lag : x.Length);
            destination[lag] = normalize ? covariance / variance : Math.ScaleB(covariance, 2 * center.Exponent);
        }
    }
}
