// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using MatrixView = System.Numerics.Tensors.ReadOnlyTensorSpan<double>;
using Status = Axiotypic.Numerics.Conditioning.ConditioningStatus;

namespace Axiotypic.Numerics.Conditioning;

/// <summary>The stages of a covariance-only update, in order.</summary>
internal enum Stage
{
    Validation,
    Innovation,
    Factorization,
    Gain,
    Covariance,
    Recheck,
}

// The study compiles the library's source, so this part can call its private methods.
internal static partial class GaussianConditioning
{
    // Repeats the linear path of Prepare as far as one stage. A stage overwrites the numbers of the one before, so
    // its cost is the difference between two calls. The result escapes, or the JIT could keep it off the heap.
    internal static object? RunThrough(Stage last, in MatrixView prior, in MatrixView design, in MatrixView noise)
    {
        if (!ValidShapes(prior, design, noise, linear: true) || !ValidEntries(prior, symmetric: true)
            || !ValidEntries(noise, symmetric: true) || !ValidEntries(design, symmetric: false)
            || CheckCovariance(prior) != Status.Success || CheckCovariance(noise) != Status.Success)
        {
            throw new InvalidOperationException("The inputs must be valid.");
        }

        if (last == Stage.Validation)
        {
            return null;
        }

        var weights = CrossCovariance(prior, design, linear: true);
        var factor = FormInnovation(weights, design, noise, linear: true);
        if (last == Stage.Innovation)
        {
            return new Conditional(factor, weights, default);
        }

        if (factor.Factor() != Status.Success)
        {
            throw new InvalidOperationException("The innovation must have a factor.");
        }

        if (last == Stage.Factorization)
        {
            return new Conditional(factor, weights, default);
        }

        foreach (var row in weights)
        {
            factor.Solve(row);
        }

        if (last == Stage.Gain)
        {
            return new Conditional(factor, weights, default);
        }

        var posterior = Joseph(prior, design, noise, weights, factor.Determinant);
        if (last == Stage.Recheck
            && (!Finite(posterior) || CheckCovariance(posterior.AsTensorSpan()) != Status.Success))
        {
            throw new InvalidOperationException("The posterior must be valid.");
        }

        return new Conditional(factor, weights, posterior);
    }

    internal static NumericMatrix<double> Posterior(in MatrixView prior, in MatrixView design, in MatrixView noise) =>
        ((Conditional)RunThrough(Stage.Recheck, prior, design, noise)!).Covariance;

    /// <summary>The factor and the unrounded residual of one update, ready for its log density.</summary>
    internal sealed class DensityInput
    {
        private readonly InnovationFactor _factor;
        private readonly ExactProductSum[] _residual;

        internal DensityInput(ReadOnlySpan<double> mean, in MatrixView prior, in MatrixView design, in MatrixView noise,
            double reading)
        {
            _factor = Prepare(prior, design, noise, linear: true).Item2!.Factor;
            _residual = [ExactProductSum.Difference(reading, 0)];
            for (var i = 0; i < mean.Length; i++)
            {
                _residual[0].AddProduct(-design[0, i], mean[i]);
            }
        }

        internal double LogDensity() => _factor.LogDensity(_residual);
    }
}
