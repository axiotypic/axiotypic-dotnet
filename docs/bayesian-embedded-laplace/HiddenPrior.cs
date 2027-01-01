// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace EmbeddedLaplaceTrial;

/// <summary>
/// The joint normal prior of the hidden values, with mean zero and covariance K. Every calculation uses
/// B = I + √W K √W, whose eigenvalues are at least one. W is diagonal and holds the curvature of the likelihood.
/// </summary>
internal abstract class HiddenPrior(int count)
{
    internal int Count => count;
    internal abstract int SettingCount { get; }

    /// <summary>The number of values to keep for K. The inverse of B takes the same number.</summary>
    internal abstract int MatrixLength { get; }

    /// <summary>
    /// Whether the hidden values are independent. Each can then limit its own step, and a factorization costs as much as a
    /// solve.
    /// </summary>
    internal abstract bool IsIndependent { get; }

    /// <summary>Writes K. Returns false if the settings give no covariance matrix.</summary>
    internal abstract bool TryFill(ReadOnlySpan<double> settings, Span<double> covariance);

    /// <summary>Multiplies K by a vector.</summary>
    internal abstract void Multiply(ReadOnlySpan<double> covariance, ReadOnlySpan<double> vector, Span<double> result);

    /// <summary>Factors B, and returns half the log of its determinant, or NaN if it has an entry that is not finite.</summary>
    /// <param name="covariance">K.</param>
    /// <param name="root">The diagonal of √W.</param>
    /// <param name="scratch">Space for B.</param>
    /// <param name="factor">The factor, or null if <see cref="Solve"/> needs none.</param>
    internal abstract double Factor(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, Span<double> scratch,
        out CholeskyFactorization? factor);

    /// <summary>Solves B x = b.</summary>
    internal abstract void Solve(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, CholeskyFactorization? factor,
        ReadOnlySpan<double> right, Span<double> result);

    /// <summary>Writes the inverse of B.</summary>
    internal abstract void Invert(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, CholeskyFactorization? factor,
        Span<double> inverse);

    /// <summary>Multiplies the inverse of B by a vector.</summary>
    internal abstract void MultiplyInverse(ReadOnlySpan<double> inverse, ReadOnlySpan<double> vector, Span<double> result);

    /// <summary>Returns a diagonal entry of the inverse of B.</summary>
    internal abstract double InverseDiagonal(ReadOnlySpan<double> inverse, int index);

    /// <summary>
    /// Adds scale · tr(G dK) for each setting, where G = ½ a aᵀ − ½ √W B⁻¹ √W + c aᵀ and dK is the derivative of K.
    /// </summary>
    internal abstract void AddSlopes(ReadOnlySpan<double> settings, ReadOnlySpan<double> covariance, ReadOnlySpan<double> inverse,
        ReadOnlySpan<double> root, ReadOnlySpan<double> a, ReadOnlySpan<double> c, double scale, Span<double> scratch,
        Span<double> slopes);

    /// <summary>Draws from the prior.</summary>
    internal abstract void Draw(ReadOnlySpan<double> covariance, IRandomSource rng, Span<double> result);
}

/// <summary>Independent hidden values, such as one for each group. The setting is their variance.</summary>
internal sealed class IndependentValues(int count) : HiddenPrior(count)
{
    internal override int SettingCount => 1;
    internal override int MatrixLength => Count;
    internal override bool IsIndependent => true;

    internal override bool TryFill(ReadOnlySpan<double> settings, Span<double> covariance)
    {
        covariance.Fill(settings[0]);
        return settings[0] > 0 && double.IsFinite(settings[0]);
    }

    internal override void Multiply(ReadOnlySpan<double> covariance, ReadOnlySpan<double> vector, Span<double> result) =>
        TensorPrimitives.Multiply(covariance, vector, result);

    internal override double Factor(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, Span<double> scratch,
        out CholeskyFactorization? factor)
    {
        factor = null;
        TensorPrimitives.Multiply(root, root, scratch);
        TensorPrimitives.Multiply(scratch, covariance, scratch);
        TensorPrimitives.LogP1<double>(scratch, scratch);
        var half = 0.5 * TensorPrimitives.Sum<double>(scratch);
        return double.IsFinite(half) ? half : double.NaN;
    }

    internal override void Solve(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, CholeskyFactorization? factor,
        ReadOnlySpan<double> right, Span<double> result)
    {
        for (var i = 0; i < right.Length; i++)
        {
            result[i] = right[i] / (1 + (root[i] * root[i] * covariance[i]));
        }
    }

    internal override void Invert(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, CholeskyFactorization? factor,
        Span<double> inverse)
    {
        for (var i = 0; i < root.Length; i++)
        {
            inverse[i] = 1 / (1 + (root[i] * root[i] * covariance[i]));
        }
    }

    internal override void MultiplyInverse(ReadOnlySpan<double> inverse, ReadOnlySpan<double> vector, Span<double> result) =>
        TensorPrimitives.Multiply(inverse, vector, result);

    internal override double InverseDiagonal(ReadOnlySpan<double> inverse, int index) => inverse[index];

    internal override void AddSlopes(ReadOnlySpan<double> settings, ReadOnlySpan<double> covariance, ReadOnlySpan<double> inverse,
        ReadOnlySpan<double> root, ReadOnlySpan<double> a, ReadOnlySpan<double> c, double scale, Span<double> scratch,
        Span<double> slopes)
    {
        var sum = 0.0;
        for (var i = 0; i < a.Length; i++)
        {
            sum += (0.5 * ((a[i] * a[i]) - (root[i] * root[i] * inverse[i]))) + (c[i] * a[i]);
        }

        slopes[0] += scale * sum;
    }

    internal override void Draw(ReadOnlySpan<double> covariance, IRandomSource rng, Span<double> result)
    {
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = Math.Sqrt(covariance[i]) * NormalDistribution.Standard.Sample(rng);
        }
    }
}

/// <summary>
/// A curve with a squared exponential covariance at distinct inputs. The settings are its length scale and its variance.
/// The jitter is added to the diagonal, as in <c>Model.GaussianProcess</c>.
/// </summary>
internal sealed class CurveValues : HiddenPrior
{
    private readonly double _jitter;

    // Half the squared distance of each pair, with its sign changed.
    private readonly double[] _distances;

    internal CurveValues(double[] inputs, double jitter) : base(inputs.Length)
    {
        _jitter = jitter;
        _distances = [.. inputs.SelectMany(x => inputs.Select(other => -0.5 * (x - other) * (x - other)))];
    }

    internal override int SettingCount => 2;
    internal override int MatrixLength => _distances.Length;
    internal override bool IsIndependent => false;

    internal override bool TryFill(ReadOnlySpan<double> settings, Span<double> covariance)
    {
        var (length, variance) = (settings[0], settings[1]);
        var precision = 1 / (length * length);
        if (!(length > 0 && variance > 0 && precision > 0 && double.IsFinite(precision) && double.IsFinite(variance)))
        {
            return false;
        }

        TensorPrimitives.Multiply(_distances, precision, covariance);
        TensorPrimitives.Exp(covariance, covariance);
        TensorPrimitives.Multiply(covariance, variance, covariance);
        for (var i = 0; i < Count; i++)
        {
            covariance[(i * Count) + i] += _jitter;
        }

        return true;
    }

    internal override void Multiply(ReadOnlySpan<double> covariance, ReadOnlySpan<double> vector, Span<double> result)
    {
        for (var i = 0; i < Count; i++)
        {
            result[i] = TensorPrimitives.Dot(covariance.Slice(i * Count, Count), vector);
        }
    }

    internal override double Factor(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, Span<double> scratch,
        out CholeskyFactorization? factor)
    {
        factor = null;
        for (var i = 0; i < Count; i++)
        {
            var row = scratch.Slice(i * Count, Count);
            TensorPrimitives.Multiply(covariance.Slice(i * Count, Count), root, row);
            TensorPrimitives.Multiply(row, root[i], row);
            row[i] += 1;
            if (!double.IsFinite(row[i]))
            {
                return double.NaN;
            }
        }

        return CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(scratch, [Count, Count]), Triangle.Lower, out factor)
            ? 0.5 * factor!.LogDeterminant()
            : double.NaN;
    }

    internal override void Solve(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, CholeskyFactorization? factor,
        ReadOnlySpan<double> right, Span<double> result) => factor!.Solve(right, result);

    internal override void Invert(ReadOnlySpan<double> covariance, ReadOnlySpan<double> root, CholeskyFactorization? factor,
        Span<double> inverse) =>
        factor!.GetInverse().AsReadOnlyTensorSpan().FlattenTo(inverse);

    internal override void MultiplyInverse(ReadOnlySpan<double> inverse, ReadOnlySpan<double> vector, Span<double> result) =>
        Multiply(inverse, vector, result);

    internal override double InverseDiagonal(ReadOnlySpan<double> inverse, int index) => inverse[(index * Count) + index];

    internal override void AddSlopes(ReadOnlySpan<double> settings, ReadOnlySpan<double> covariance, ReadOnlySpan<double> inverse,
        ReadOnlySpan<double> root, ReadOnlySpan<double> a, ReadOnlySpan<double> c, double scale, Span<double> scratch,
        Span<double> slopes)
    {
        // The covariance without jitter is variance · exp(d / length²), where d is the stored distance.
        var (length, variance) = (settings[0], settings[1]);
        var (forLength, forVariance) = (0.0, 0.0);
        var terms = scratch[..Count];
        for (var i = 0; i < Count; i++)
        {
            TensorPrimitives.Multiply(inverse.Slice(i * Count, Count), root, terms);
            TensorPrimitives.Multiply(terms, -0.5 * root[i], terms);
            TensorPrimitives.MultiplyAdd(a, (0.5 * a[i]) + c[i], terms, terms);
            forVariance -= terms[i] * _jitter;
            TensorPrimitives.Multiply(terms, covariance.Slice(i * Count, Count), terms);
            forVariance += TensorPrimitives.Sum<double>(terms);
            forLength += TensorPrimitives.Dot(terms, _distances.AsSpan(i * Count, Count));
        }

        slopes[0] -= scale * 2 * forLength / (length * length * length);
        slopes[1] += scale * forVariance / variance;
    }

    internal override void Draw(ReadOnlySpan<double> covariance, IRandomSource rng, Span<double> result)
    {
        var lower = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(covariance, [Count, Count]), Triangle.Lower).GetL();
        var normals = new double[Count];
        for (var i = 0; i < normals.Length; i++)
        {
            normals[i] = NormalDistribution.Standard.Sample(rng);
        }

        Matrix.MultiplyVector(lower.AsReadOnlyTensorSpan(), normals, result);
    }
}
