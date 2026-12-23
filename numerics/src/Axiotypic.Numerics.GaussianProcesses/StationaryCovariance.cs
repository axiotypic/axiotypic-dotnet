// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.GaussianProcesses;

/// <summary>Stationary covariance functions for a real-valued input.</summary>
public enum GaussianProcessKernel
{
    /// <summary>Squared exponential (radial basis function).</summary>
    SquaredExponential,
    /// <summary>Matérn with smoothness 3/2.</summary>
    Matern32,
    /// <summary>Matérn with smoothness 5/2.</summary>
    Matern52,
}

/// <summary>A one-dimensional stationary kernel parameterized by length scale and marginal variance.</summary>
/// <remarks>Rasmussen and Williams (2006), Gaussian Processes for Machine Learning, chapter 4.</remarks>
public sealed class StationaryCovariance
{
    /// <summary>Creates a kernel with finite, strictly positive scale and variance.</summary>
    public StationaryCovariance(double lengthScale, double variance,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential)
    {
        if (!(lengthScale > 0) || !double.IsFinite(lengthScale))
        {
            throw new ArgumentOutOfRangeException(nameof(lengthScale));
        }

        if (!(variance > 0) || !double.IsFinite(variance))
        {
            throw new ArgumentOutOfRangeException(nameof(variance));
        }

        if (!Enum.IsDefined(kernel))
        {
            throw new ArgumentOutOfRangeException(nameof(kernel));
        }

        LengthScale = lengthScale;
        Variance = variance;
        Kernel = kernel;
    }

    /// <summary>Gets the distance scale in input units.</summary>
    public double LengthScale { get; }
    /// <summary>Gets the latent marginal variance, excluding noise and jitter.</summary>
    public double Variance { get; }
    /// <summary>Gets the covariance family.</summary>
    public GaussianProcessKernel Kernel { get; }

    /// <summary>Evaluates the covariance between two finite input coordinates.</summary>
    public double Evaluate(double x, double y)
    {
        CheckInput(x, nameof(x));
        CheckInput(y, nameof(y));
        return Variance * Correlation(Kernel, x, y, LengthScale, out _);
    }

    /// <summary>Fills a symmetric training covariance without observation noise or jitter.</summary>
    public void Fill(ReadOnlySpan<double> inputs, TensorSpan<double> destination)
    {
        CheckInputs(inputs, nameof(inputs));
        CheckShape(destination, inputs.Length, inputs.Length);
        for (var i = 0; i < inputs.Length; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                destination[i, j] = destination[j, i] = Evaluate(inputs[i], inputs[j]);
            }
        }
    }

    /// <summary>Fills the rectangular cross-covariance indexed by [first, second].</summary>
    public void Cross(ReadOnlySpan<double> first, ReadOnlySpan<double> second, TensorSpan<double> destination)
    {
        CheckInputs(first, nameof(first));
        CheckInputs(second, nameof(second));
        CheckShape(destination, first.Length, second.Length);
        for (var i = 0; i < first.Length; i++)
        {
            for (var j = 0; j < second.Length; j++)
            {
                destination[i, j] = Evaluate(first[i], second[j]);
            }
        }
    }

    /// <summary>Writes the latent marginal variances without constructing a square matrix.</summary>
    public void Diagonal(ReadOnlySpan<double> inputs, Span<double> destination)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, inputs.Length);
        CheckInputs(inputs, nameof(inputs));
        destination[..inputs.Length].Fill(Variance);
    }

    private static void CheckInput(double value, string name)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The input must be finite.");
        }
    }

    private static void CheckInputs(ReadOnlySpan<double> values, string name)
    {
        foreach (var value in values)
        {
            CheckInput(value, name);
        }
    }

    private static void CheckShape(TensorSpan<double> destination, int rows, int columns)
    {
        if (destination.Rank != 2 || destination.Lengths[0] != rows || destination.Lengths[1] != columns ||
            (rows > 1 && destination.Strides[0] == 0) || (columns > 1 && destination.Strides[1] == 0))
        {
            throw new ArgumentException("Supply distinct storage for every covariance entry.", nameof(destination));
        }
    }

    // Return d correlation / d log(length scale) alongside the correlation.
    internal static double Correlation(GaussianProcessKernel kernel, double x, double y, double scale, out double derivative)
    {
        var distance = Math.Abs(x - y);
        var r = double.IsFinite(distance) ? distance / scale : Math.Abs(x / scale - y / scale);
        if (r > 800)
        {
            derivative = 0;
            return 0;
        }

        if (kernel == GaussianProcessKernel.SquaredExponential)
        {
            var value = Math.Exp(-0.5 * r * r);
            derivative = r * r * value;
            return value;
        }

        var t = (kernel == GaussianProcessKernel.Matern32 ? Math.Sqrt(3) : Math.Sqrt(5)) * r;
        var decay = Math.Exp(-t);
        if (kernel == GaussianProcessKernel.Matern32)
        {
            derivative = t * t * decay;
            return (1 + t) * decay;
        }

        derivative = t * t * (1 + t) * decay / 3;
        return (1 + t + t * t / 3) * decay;
    }
}
